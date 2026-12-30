using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Centik.Services;

public class GeminiApiService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(45)
    };

    private sealed class ChatTurn
    {
        public string Role { get; init; } = "user"; // "user" or "model"
        public string Text { get; init; } = "";
        public string? ImageJpegBase64 { get; init; }
    }

    private readonly List<ChatTurn> _history = new();

    public void ClearHistory() => _history.Clear();

    public string? CaptureMonitorJpegBase64(int monitorIndex)
    {
        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length == 0) return null;
            int idx = Math.Clamp(monitorIndex, 0, screens.Length - 1);
            var bounds = screens[idx].Bounds;

            using var rawBmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(rawBmp))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }

            // Downscale to max 1280px width for fast multimodal upload
            int targetW = Math.Min(1280, bounds.Width);
            int targetH = (int)Math.Round((double)bounds.Height * targetW / bounds.Width);

            using var scaled = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
            using (var gs = Graphics.FromImage(scaled))
            {
                gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
                gs.DrawImage(rawBmp, 0, 0, targetW, targetH);
            }

            using var ms = new MemoryStream();
            var jpegCodec = GetJpegEncoder();
            if (jpegCodec != null)
            {
                var encParams = new EncoderParameters(1);
                encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 78L);
                scaled.Save(ms, jpegCodec, encParams);
            }
            else
            {
                scaled.Save(ms, ImageFormat.Jpeg);
            }

            return Convert.ToBase64String(ms.ToArray());
        }
        catch
        {
            return null;
        }
    }

    public async Task<(bool Ok, string Reply)> SendChatAsync(string apiKey, string model, string prompt, string? rawJpegBase64 = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "Lütfen önce üstteki 🔑 API Anahtarı bölümünden ücretsiz Google AI Studio Gemini API anahtarınızı girin (veya üstten 🌐 Google Hesap modunu kullanın).");

        if (string.IsNullOrWhiteSpace(model))
            model = "gemini-2.5-flash";

        var userTurn = new ChatTurn
        {
            Role = "user",
            Text = prompt,
            ImageJpegBase64 = string.IsNullOrWhiteSpace(rawJpegBase64) ? null : rawJpegBase64
        };
        _history.Add(userTurn);

        // Keep last 14 turns for clean context window
        while (_history.Count > 14)
            _history.RemoveAt(0);

        try
        {
            var contents = new List<object>();
            foreach (var turn in _history)
            {
                var parts = new List<object>();
                if (!string.IsNullOrEmpty(turn.ImageJpegBase64))
                {
                    parts.Add(new
                    {
                        inline_data = new
                        {
                            mime_type = "image/jpeg",
                            data = turn.ImageJpegBase64
                        }
                    });
                }
                parts.Add(new { text = string.IsNullOrWhiteSpace(turn.Text) ? "Bu görseli açıkla." : turn.Text });
                contents.Add(new { role = turn.Role, parts });
            }

            var payloadObj = new
            {
                system_instruction = new
                {
                    parts = new[]
                    {
                        new { text = "Sen Windows masaüstünün üst çentiğinde (Çentik Dynamic Island) çalışan hızlı, zeki ve samimi Gemini yapay zeka asistanısın. Yanıtlarını Türkçe, net, okunaklı ve pratik şekilde ver." }
                    }
                },
                contents
            };

            string jsonBody = JsonSerializer.Serialize(payloadObj);
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model.Trim())}:generateContent?key={Uri.EscapeDataString(apiKey.Trim())}";

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };

            using var resp = await Http.SendAsync(req);
            string respText = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                _history.Remove(userTurn);
                string errDetail = TryExtractApiError(respText) ?? $"HTTP {(int)resp.StatusCode}";
                return (false, $"Gemini API Hatası: {errDetail}");
            }

            string? reply = ExtractCandidateText(respText);
            if (string.IsNullOrWhiteSpace(reply))
            {
                _history.Remove(userTurn);
                return (false, "Gemini boş yanıt döndürdü.");
            }

            _history.Add(new ChatTurn
            {
                Role = "model",
                Text = reply
            });

            return (true, reply);
        }
        catch (TaskCanceledException)
        {
            _history.Remove(userTurn);
            return (false, "İstek zaman aşımına uğradı. İnternet bağlantınızı kontrol edin.");
        }
        catch (Exception ex)
        {
            _history.Remove(userTurn);
            return (false, $"Bağlantı hatası: {ex.Message}");
        }
    }

    private static string? ExtractCandidateText(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
            {
                var first = cands[0];
                if (first.TryGetProperty("content", out var content) &&
                    content.TryGetProperty("parts", out var parts))
                {
                    var sb = new StringBuilder();
                    foreach (var p in parts.EnumerateArray())
                    {
                        if (p.TryGetProperty("text", out var t))
                            sb.Append(t.GetString());
                    }
                    return sb.ToString().Trim();
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static string? TryExtractApiError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var err) &&
                err.TryGetProperty("message", out var msg))
            {
                return msg.GetString();
            }
        }
        catch
        {
        }
        return null;
    }

    private static ImageCodecInfo? GetJpegEncoder()
    {
        foreach (var codec in ImageCodecInfo.GetImageDecoders())
        {
            if (codec.FormatID == ImageFormat.Jpeg.Guid)
                return codec;
        }
        return null;
    }
}
