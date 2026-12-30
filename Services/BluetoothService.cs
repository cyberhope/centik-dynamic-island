using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Centik.Models;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

namespace Centik.Services;

public class BluetoothService
{
    private const string PropIsConnected = "System.Devices.Aep.IsConnected";
    private const string PropCategory = "System.Devices.Aep.Category";
    private const string PropDeviceAddress = "System.Devices.Aep.DeviceAddress";
    private const string PropBatteryPercent = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    private const string PairedBtAndBleSelector =
        "System.Devices.DevObjectType:=5 AND " +
        "(System.Devices.Aep.ProtocolId:=\"{E0CBF06C-CD8B-4647-BB8A-263B43F0F974}\" OR " +
        "System.Devices.Aep.ProtocolId:=\"{BB7BB05E-5972-42B5-94FC-76EAA7084D49}\") AND " +
        "System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";

    private readonly SemaphoreSlim _pollLock = new(1, 1);
    private readonly Dictionary<string, bool> _knownConnectionStates = new(StringComparer.OrdinalIgnoreCase);
    private bool _seededInitial;

    public event Action<BluetoothDeviceDto, bool>? DeviceConnectionChanged; // (device, isNowConnected)

    public bool Enabled { get; set; } = true;

    public async Task<(bool HasAdapter, bool RadioOn, List<BluetoothDeviceDto> Devices)> GetStatusAndPollAsync()
    {
        bool hasAdapter = false;
        bool radioOn = false;

        try
        {
            var radios = await Radio.GetRadiosAsync();
            var btRadio = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (btRadio != null)
            {
                hasAdapter = true;
                radioOn = btRadio.State == RadioState.On;
            }
        }
        catch
        {
        }

        var devices = await QueryPairedDevicesAsync();
        return (hasAdapter, radioOn, devices);
    }

    public async Task<bool> SetRadioStateAsync(bool turnOn)
    {
        try
        {
            var radios = await Radio.GetRadiosAsync();
            var btRadio = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (btRadio == null) return false;

            var access = await Radio.RequestAccessAsync();
            if (access != RadioAccessStatus.Allowed) return false;

            var res = await btRadio.SetStateAsync(turnOn ? RadioState.On : RadioState.Off);
            return res == RadioAccessStatus.Allowed;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> TryPingConnectDeviceAsync(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        try
        {
            if (deviceId.Contains("BluetoothLE", StringComparison.OrdinalIgnoreCase))
            {
                using var ble = await BluetoothLEDevice.FromIdAsync(deviceId);
                if (ble != null)
                {
                    _ = await ble.GetGattServicesAsync(BluetoothCacheMode.Uncached);
                    return true;
                }
            }
            else
            {
                using var bt = await BluetoothDevice.FromIdAsync(deviceId);
                if (bt != null)
                {
                    _ = await bt.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
                    return true;
                }
            }
        }
        catch
        {
        }
        return false;
    }

    public async Task<List<BluetoothDeviceDto>> QueryPairedDevicesAsync()
    {
        if (!await _pollLock.WaitAsync(120))
            return new List<BluetoothDeviceDto>();

        try
        {
            string[] props = { PropIsConnected, PropCategory, PropDeviceAddress, PropBatteryPercent };
            var collection = await DeviceInformation.FindAllAsync(PairedBtAndBleSelector, props);

            var byKey = new Dictionary<string, BluetoothDeviceDto>(StringComparer.OrdinalIgnoreCase);

            foreach (var di in collection)
            {
                string name = (di.Name ?? "").Trim();
                if (string.IsNullOrWhiteSpace(name)) continue;

                bool isConnected = di.Properties.TryGetValue(PropIsConnected, out var connObj) && connObj is bool b && b;
                string addr = di.Properties.TryGetValue(PropDeviceAddress, out var addrObj) ? (addrObj?.ToString() ?? "") : "";
                string catRaw = "";
                if (di.Properties.TryGetValue(PropCategory, out var catObj) && catObj != null)
                {
                    if (catObj is IEnumerable<string> strList)
                        catRaw = string.Join(",", strList);
                    else
                        catRaw = catObj.ToString() ?? "";
                }

                int battery = -1;
                if (di.Properties.TryGetValue(PropBatteryPercent, out var batObj) && batObj != null)
                {
                    if (batObj is byte by && by <= 100) battery = by;
                    else if (int.TryParse(batObj.ToString(), out int bi) && bi is >= 0 and <= 100) battery = bi;
                }

                string kind = ClassifyDeviceKind(name, catRaw);
                string dedupKey = !string.IsNullOrWhiteSpace(addr) ? addr : name;

                if (byKey.TryGetValue(dedupKey, out var existing))
                {
                    if (isConnected && !existing.IsConnected)
                    {
                        existing.IsConnected = true;
                        existing.Id = di.Id;
                    }
                    if (battery >= 0 && existing.BatteryPercent < 0)
                        existing.BatteryPercent = battery;
                    if (existing.Kind == "device" && kind != "device")
                        existing.Kind = kind;
                }
                else
                {
                    byKey[dedupKey] = new BluetoothDeviceDto
                    {
                        Id = di.Id,
                        Name = name,
                        Address = addr,
                        IsConnected = isConnected,
                        BatteryPercent = battery,
                        Kind = kind
                    };
                }
            }

            var list = byKey.Values
                .OrderByDescending(d => d.IsConnected)
                .ThenBy(d => d.Name)
                .ToList();

            // Check live connection / disconnection transitions for AirPods-style Notch Capsule!
            foreach (var dev in list)
            {
                string key = !string.IsNullOrEmpty(dev.Address) ? dev.Address : dev.Name;
                if (_knownConnectionStates.TryGetValue(key, out bool prevConn))
                {
                    if (prevConn != dev.IsConnected)
                    {
                        _knownConnectionStates[key] = dev.IsConnected;
                        if (_seededInitial && Enabled)
                        {
                            DeviceConnectionChanged?.Invoke(dev, dev.IsConnected);
                        }
                    }
                }
                else
                {
                    _knownConnectionStates[key] = dev.IsConnected;
                    if (_seededInitial && dev.IsConnected && Enabled)
                    {
                        DeviceConnectionChanged?.Invoke(dev, true);
                    }
                }
            }

            _seededInitial = true;
            return list;
        }
        catch
        {
            return new List<BluetoothDeviceDto>();
        }
        finally
        {
            _pollLock.Release();
        }
    }

    private static string ClassifyDeviceKind(string name, string categoryRaw)
    {
        string combined = $"{name} {categoryRaw}".ToLowerInvariant();
        if (combined.Contains("audio") || combined.Contains("headphone") || combined.Contains("headset") ||
            combined.Contains("airpod") || combined.Contains("buds") || combined.Contains("ear") ||
            combined.Contains("kulak") || combined.Contains("speaker") || combined.Contains("jbl") ||
            combined.Contains("sony") || combined.Contains("anker") || combined.Contains("soundcore") ||
            combined.Contains("bose") || combined.Contains("marshall") || combined.Contains("hyperx"))
        {
            return "headphones";
        }
        if (combined.Contains("game") || combined.Contains("controller") || combined.Contains("xbox") ||
            combined.Contains("dualshock") || combined.Contains("dualsense") || combined.Contains("wireless controller") ||
            combined.Contains("joy-con") || combined.Contains("gamepad"))
        {
            return "gamepad";
        }
        if (combined.Contains("mouse") || combined.Contains("keyboard") || combined.Contains("input") ||
            combined.Contains("logi") || combined.Contains("mx ") || combined.Contains("razer") ||
            combined.Contains("keychron"))
        {
            return "input";
        }
        if (combined.Contains("phone") || combined.Contains("iphone") || combined.Contains("galaxy") ||
            combined.Contains("redmi") || combined.Contains("xiaomi"))
        {
            return "phone";
        }
        return "device";
    }
}
