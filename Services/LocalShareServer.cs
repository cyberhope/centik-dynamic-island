using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Centik.Services;

public class LocalShareServer : IDisposable
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly string _token = Guid.NewGuid().ToString("N")[..10];
    private int _port;

    public string? SharedFilePath { get; set; }
    public string ReceiveFolder { get; }
    public bool IsRunning => _listener != null;

    public event Action<string, string>? FileReceivedFromPhone; // (fileName, fullPath)

    public LocalShareServer()
    {
        ReceiveFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "Centik Paylasim");
    }

    public string StartOrGetShareUrl(string? fileToShare = null)
    {
        if (!string.IsNullOrWhiteSpace(fileToShare) && File.Exists(fileToShare))
            SharedFilePath = fileToShare;

        if (_listener == null)
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Any, 0);
            _listener.Start();
            _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = AcceptLoopAsync(_cts.Token);
        }

        string ip = GetLocalLanIp();
        return $"http://{ip}:{_port}/s/{_token}";
    }

    public void StopServer()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener != null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        await using (var stream = client.GetStream())
        {
            try
            {
                // Read HTTP request headers up to \r\n\r\n
                var headerBuf = new MemoryStream();
                byte[] one = new byte[1];
                int matchState = 0;
                while (headerBuf.Length < 16384)
                {
                    int r = await stream.ReadAsync(one.AsMemory(0, 1), ct);
                    if (r <= 0) return;
                    headerBuf.WriteByte(one[0]);
                    byte b = one[0];
                    if ((matchState == 0 || matchState == 2) && b == '\r') matchState++;
                    else if ((matchState == 1 || matchState == 3) && b == '\n') matchState++;
                    else matchState = 0;
                    if (matchState == 4) break;
                }

                string headerText = Encoding.UTF8.GetString(headerBuf.ToArray());
                string[] lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0) return;

                string[] reqParts = lines[0].Split(' ');
                if (reqParts.Length < 2) return;
                string method = reqParts[0].ToUpperInvariant();
                string rawTarget = reqParts[1];

                long contentLength = 0;
                foreach (var ln in lines.Skip(1))
                {
                    if (ln.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        _ = long.TryParse(ln["Content-Length:".Length..].Trim(), out contentLength);
                }

                string basePrefix = $"/s/{_token}";
                if (!rawTarget.StartsWith(basePrefix, StringComparison.Ordinal))
                {
                    await WriteTextResponseAsync(stream, "403 Forbidden", "text/plain; charset=utf-8", "Yetkisiz erisim.");
                    return;
                }

                string subRoute = rawTarget[basePrefix.Length..];

                // 1) Download shared PC file onto phone
                if (method == "GET" && subRoute.StartsWith("/download", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(SharedFilePath) || !File.Exists(SharedFilePath))
                    {
                        await WriteTextResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Paylasilan dosya bulunamadi.");
                        return;
                    }

                    var fi = new FileInfo(SharedFilePath);
                    string safeName = Uri.EscapeDataString(fi.Name);
                    string respHdr =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/octet-stream\r\n" +
                        $"Content-Length: {fi.Length}\r\n" +
                        $"Content-Disposition: attachment; filename*=UTF-8''{safeName}\r\n" +
                        "Connection: close\r\n\r\n";

                    byte[] hdrBytes = Encoding.ASCII.GetBytes(respHdr);
                    await stream.WriteAsync(hdrBytes, ct);

                    await using var fs = new FileStream(SharedFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
                    await fs.CopyToAsync(stream, 65536, ct);
                    return;
                }

                // 2) Upload file from phone to PC Desktop\Centik Paylasim
                if (method == "POST" && subRoute.StartsWith("/upload", StringComparison.OrdinalIgnoreCase))
                {
                    string fileName = "TelefonDosyasi.bin";
                    int qIdx = subRoute.IndexOf("name=", StringComparison.OrdinalIgnoreCase);
                    if (qIdx >= 0)
                    {
                        string rawName = subRoute[(qIdx + 5)..];
                        int amp = rawName.IndexOf('&');
                        if (amp >= 0) rawName = rawName[..amp];
                        fileName = Path.GetFileName(Uri.UnescapeDataString(rawName));
                        if (string.IsNullOrWhiteSpace(fileName)) fileName = $"Telefon_{DateTime.Now:HHmmss}.dat";
                    }

                    Directory.CreateDirectory(ReceiveFolder);
                    string destPath = Path.Combine(ReceiveFolder, fileName);
                    int n = 1;
                    while (File.Exists(destPath))
                    {
                        destPath = Path.Combine(ReceiveFolder, $"{Path.GetFileNameWithoutExtension(fileName)}_{n}{Path.GetExtension(fileName)}");
                        n++;
                    }

                    await using (var outFs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                    {
                        long remaining = Math.Min(contentLength, 1024L * 1024L * 1500L); // up to 1.5 GB
                        byte[] buf = new byte[65536];
                        while (remaining > 0)
                        {
                            int toRead = (int)Math.Min(buf.Length, remaining);
                            int read = await stream.ReadAsync(buf.AsMemory(0, toRead), ct);
                            if (read <= 0) break;
                            await outFs.WriteAsync(buf.AsMemory(0, read), ct);
                            remaining -= read;
                        }
                    }

                    FileReceivedFromPhone?.Invoke(Path.GetFileName(destPath), destPath);
                    await WriteTextResponseAsync(stream, "200 OK", "application/json; charset=utf-8", "{\"ok\":true}");
                    return;
                }

                // 3) Mobile Web UI Page
                string html = BuildMobilePageHtml();
                await WriteTextResponseAsync(stream, "200 OK", "text/html; charset=utf-8", html);
            }
            catch
            {
            }
        }
    }

    private string BuildMobilePageHtml()
    {
        bool hasFile = !string.IsNullOrEmpty(SharedFilePath) && File.Exists(SharedFilePath);
        string fileCard = "<div class='sub'>Bilgisayardan paylaşılmış aktif bir dosya yok, ancak telefonunuzdan bilgisayara hemen dosya gönderebilirsiniz.</div>";
        if (hasFile)
        {
            var fi = new FileInfo(SharedFilePath!);
            double mb = fi.Length / (1024.0 * 1024.0);
            string sz = mb >= 1 ? $"{mb:0.1} MB" : $"{Math.Max(1, fi.Length / 1024)} KB";
            string escName = WebUtility.HtmlEncode(fi.Name);
            fileCard = $@"
              <div class='file-box'>
                <div class='fn'>{escName}</div>
                <div class='sub'>{sz} • Bilgisayardan Hazır</div>
                <a class='btn primary' href='/s/{_token}/download'>⬇️ Telefona İndir</a>
              </div>";
        }

        return $@"<!DOCTYPE html><html lang='tr'><head><meta charset='utf-8'/>
<meta name='viewport' content='width=device-width,initial-scale=1'/>
<title>Çentik Kablosuz Aktarım</title>
<style>
  body{{margin:0;padding:22px;background:#09090f;color:#f5f7ff;font-family:system-ui,sans-serif;display:flex;flex-direction:column;gap:16px;max-width:460px;margin-inline:auto}}
  .card{{background:rgba(255,255,255,0.06);border:1px solid rgba(255,255,255,0.12);border-radius:18px;padding:18px;display:flex;flex-direction:column;gap:12px}}
  h2{{margin:0;font-size:19px}} .sub{{color:#9aa3bc;font-size:13px}} .fn{{font-weight:700;font-size:15px;word-break:break-all}}
  .file-box{{display:flex;flex-direction:column;gap:8px}}
  .btn{{display:block;text-align:center;text-decoration:none;padding:13px;border-radius:12px;font-weight:700;font-size:15px;border:none;cursor:pointer}}
  .primary{{background:linear-gradient(135deg,#8b5cf6,#6366f1);color:#fff}}
  .upload-lbl{{background:rgba(16,185,129,0.2);border:1.5px dashed #10b981;color:#a7f3d0;padding:18px;border-radius:14px;text-align:center;font-weight:700;cursor:pointer}}
  input[type=file]{{display:none}} #st{{font-size:13px;color:#fcd34d;text-align:center}}
</style></head><body>
  <h2>✨ Çentik Wi-Fi Aktarım</h2>
  <div class='card'>
    <div><b>💻 Bilgisayardan Telefona</b></div>
    {fileCard}
  </div>
  <div class='card'>
    <div><b>📱 Telefondan Bilgisayara Gönder</b></div>
    <div class='sub'>Seçtiğiniz fotoğraf ve dosyalar doğrudan bilgisayar masaüstündeki <b>Centik Paylasim</b> klasörüne kaydedilir.</div>
    <label class='upload-lbl'>➕ Fotoğraf veya Dosya Seç<input id='f' type='file' multiple/></label>
    <div id='st'></div>
  </div>
<script>
document.getElementById('f').addEventListener('change', async (e)=>{{
  const files = Array.from(e.target.files||[]);
  const st = document.getElementById('st');
  for(let i=0;i<files.length;i++){{
    const file = files[i];
    st.textContent = `Gönderiliyor (${{i+1}}/${{files.length}}): ${{file.name}}...`;
    await fetch(`/s/{_token}/upload?name=${{encodeURIComponent(file.name)}}`, {{method:'POST', body:file}});
  }}
  st.textContent = `✅ ${{files.length}} dosya bilgisayara gönderildi!`;
}});
</script></body></html>";
    }

    private static async Task WriteTextResponseAsync(NetworkStream stream, string status, string contentType, string body)
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        string hdr =
            $"HTTP/1.1 {status}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(hdr));
        await stream.WriteAsync(bodyBytes);
    }

    public static string GetLocalLanIp()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var ipv4 = ni.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address));
                if (ipv4 != null)
                    return ipv4.Address.ToString();
            }
        }
        catch
        {
        }
        return "127.0.0.1";
    }

    public void Dispose() => StopServer();
}
