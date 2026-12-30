using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Centik.Models;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Centik.Services;

public class MediaService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string _cachedThumbKey = "";
    private string? _cachedThumbBase64;

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        }
        catch
        {
            _manager = null;
        }
    }

    private GlobalSystemMediaTransportControlsSession? GetBestSession()
    {
        if (_manager == null) return null;
        try
        {
            var sessions = _manager.GetSessions();
            if (sessions != null)
            {
                foreach (var s in sessions)
                {
                    if (s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                        return s;
                }
            }
            return _manager.GetCurrentSession();
        }
        catch
        {
            return null;
        }
    }

    public async Task<MediaStateDto> GetCurrentStateAsync()
    {
        if (_manager == null)
            await InitializeAsync();

        var session = GetBestSession();
        if (session == null)
            return new MediaStateDto { HasMedia = false };

        if (!await _lock.WaitAsync(150))
            return new MediaStateDto { HasMedia = false };

        try
        {
            var playback = session.GetPlaybackInfo();
            bool isPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var props = await session.TryGetMediaPropertiesAsync();
            string title = props?.Title ?? "";
            string artist = props?.Artist ?? "";
            string album = props?.AlbumTitle ?? "";

            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(artist))
                return new MediaStateDto { HasMedia = false };

            string sourceApp = FormatSourceApp(session.SourceAppUserModelId);

            double posSec = 0;
            double durSec = 0;
            try
            {
                var timeline = session.GetTimelineProperties();
                if (timeline != null)
                {
                    durSec = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
                    var rawPos = (timeline.Position - timeline.StartTime).TotalSeconds;
                    if (isPlaying && timeline.LastUpdatedTime != default && timeline.LastUpdatedTime.Year > 2000)
                    {
                        var elapsed = (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds;
                        if (elapsed > 0 && elapsed < 3600)
                            rawPos += elapsed;
                    }
                    posSec = durSec > 0 ? Math.Clamp(rawPos, 0, durSec) : Math.Max(0, rawPos);
                }
            }
            catch
            {
            }

            string thumbKey = $"{sourceApp}|{title}|{artist}";
            if (thumbKey != _cachedThumbKey)
            {
                _cachedThumbKey = thumbKey;
                _cachedThumbBase64 = await ReadThumbnailBase64Async(props?.Thumbnail);
            }

            return new MediaStateDto
            {
                HasMedia = true,
                IsPlaying = isPlaying,
                Title = title,
                Artist = artist,
                Album = album,
                SourceApp = sourceApp,
                SourceAumid = session.SourceAppUserModelId ?? "",
                PositionSec = Math.Round(posSec, 1),
                DurationSec = Math.Round(durSec, 1),
                ThumbnailBase64 = _cachedThumbBase64
            };
        }
        catch
        {
            return new MediaStateDto { HasMedia = false };
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task PlayPauseAsync()
    {
        try
        {
            var s = GetBestSession();
            if (s != null) await s.TryTogglePlayPauseAsync();
        }
        catch { }
    }

    public async Task NextAsync()
    {
        try
        {
            var s = GetBestSession();
            if (s != null) await s.TrySkipNextAsync();
        }
        catch { }
    }

    public async Task PreviousAsync()
    {
        try
        {
            var s = GetBestSession();
            if (s != null) await s.TrySkipPreviousAsync();
        }
        catch { }
    }

    public async Task SeekAsync(double positionSeconds)
    {
        try
        {
            var s = GetBestSession();
            if (s == null) return;
            var tl = s.GetTimelineProperties();
            var target = (tl?.StartTime ?? TimeSpan.Zero) + TimeSpan.FromSeconds(Math.Max(0, positionSeconds));
            await s.TryChangePlaybackPositionAsync(target.Ticks);
        }
        catch { }
    }

    private static async Task<string?> ReadThumbnailBase64Async(IRandomAccessStreamReference? thumbRef)
    {
        if (thumbRef == null) return null;
        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbRef.OpenReadAsync();
            if (stream == null || stream.Size == 0) return null;

            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms);
            byte[] bytes = ms.ToArray();
            if (bytes.Length == 0) return null;

            string mime = string.IsNullOrWhiteSpace(stream.ContentType) ? "image/png" : stream.ContentType;
            return $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
        }
        catch
        {
            return null;
        }
    }

    private static string FormatSourceApp(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return "Medya";
        string lower = aumid.ToLowerInvariant();
        if (lower.Contains("spotify")) return "Spotify";
        if (lower.Contains("chrome")) return "Chrome";
        if (lower.Contains("msedge") || lower.Contains("edge")) return "Edge";
        if (lower.Contains("firefox")) return "Firefox";
        if (lower.Contains("opera")) return "Opera";
        if (lower.Contains("brave")) return "Brave";
        if (lower.Contains("applemusic") || lower.Contains("itunes")) return "Apple Music";
        if (lower.Contains("vlc")) return "VLC";
        if (lower.Contains("zunemusic") || lower.Contains("mediaplayer")) return "Media Player";
        string clean = Path.GetFileNameWithoutExtension(aumid);
        return string.IsNullOrWhiteSpace(clean) ? "Medya" : clean;
    }
}
