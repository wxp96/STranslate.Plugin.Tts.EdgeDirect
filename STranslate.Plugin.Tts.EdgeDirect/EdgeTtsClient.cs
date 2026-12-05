using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace STranslate.Plugin.Tts.EdgeDirect;

/// <summary>
/// 直连微软 Edge 大声朗读 WebSocket 服务，返回标准 MP3 字节流。
/// </summary>
internal static class EdgeTtsClient
{
    private const string TrustedClientToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";
    private const string ChromiumFullVersion = "130.0.2849.68";
    private const string ChromiumMajorVersion = "130";
    private const string SecMsGecVersion = $"1-{ChromiumFullVersion}";
    private const long WinEpochSeconds = 11644473600L;
    private const long SecMsGecWindowSeconds = 300L;

    private static readonly string UserAgent =
        $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{ChromiumMajorVersion}.0.0.0 Safari/537.36 Edg/{ChromiumMajorVersion}.0.0.0";

    public static async Task<byte[]> SynthesizeMp3Async(
        string text,
        string voice,
        double speed,
        int pitch,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 3, 60)));
        var ct = timeoutCts.Token;

        var connectionId = Guid.NewGuid().ToString("N");
        var secMsGec = GenerateSecMsGec();
        var wsUri = new Uri(
            $"wss://speech.platform.bing.com/consumer/speech/synthesize/readaloud/edge/v1" +
            $"?TrustedClientToken={TrustedClientToken}" +
            $"&ConnectionId={connectionId}" +
            $"&Sec-MS-GEC={secMsGec}" +
            $"&Sec-MS-GEC-Version={SecMsGecVersion}");

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Pragma", "no-cache");
        ws.Options.SetRequestHeader("Cache-Control", "no-cache");
        ws.Options.SetRequestHeader("Origin", "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
        ws.Options.SetRequestHeader("User-Agent", UserAgent);
        ws.Options.SetRequestHeader("Accept-Encoding", "gzip, deflate, br");
        ws.Options.SetRequestHeader("Accept-Language", "en-US,en;q=0.9");

        await ws.ConnectAsync(wsUri, ct);

        var timestamp = DateTime.UtcNow.ToString("ddd MMM dd yyyy HH:mm:ss 'GMT+0000 (Coordinated Universal Time)'", CultureInfo.InvariantCulture);

        // 1. 发送音频格式配置（MP3，兼容 STranslate AudioPlayer）
        var configMessage =
            $"X-Timestamp:{timestamp}\r\n" +
            "Content-Type:application/json; charset=utf-8\r\n" +
            "Path:speech.config\r\n\r\n" +
            "{\"context\":{\"synthesis\":{\"audio\":{\"metadataoptions\":{\"sentenceBoundaryEnabled\":\"false\",\"wordBoundaryEnabled\":\"false\"},\"outputFormat\":\"audio-24khz-48kbitrate-mono-mp3\"}}}}";

        await SendTextAsync(ws, configMessage, ct);

        // 2. 发送 SSML 合成请求
        var requestId = Guid.NewGuid().ToString("N");
        var ssml = BuildSsml(text, voice, speed, pitch);
        var ssmlMessage =
            $"X-RequestId:{requestId}\r\n" +
            "Content-Type:application/ssml+xml\r\n" +
            $"X-Timestamp:{timestamp}Z\r\n" +
            "Path:ssml\r\n\r\n" +
            ssml;

        await SendTextAsync(ws, ssmlMessage, ct);

        // 3. 循环接收音频分片直到 turn.end
        using var audioBuffer = new MemoryStream();
        var receiveChunk = new byte[16 * 1024];

        while (ws.State == WebSocketState.Open)
        {
            using var messageStream = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(receiveChunk, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                if (result.Count > 0)
                    messageStream.Write(receiveChunk, 0, result.Count);
            }
            while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Close)
                break;

            if (result.MessageType == WebSocketMessageType.Text)
            {
                var textPayload = Encoding.UTF8.GetString(messageStream.GetBuffer(), 0, (int)messageStream.Length);
                if (textPayload.Contains("Path:turn.end", StringComparison.OrdinalIgnoreCase))
                    break;
            }
            else if (result.MessageType == WebSocketMessageType.Binary)
            {
                ExtractAudioPayload(messageStream.GetBuffer().AsSpan(0, (int)messageStream.Length), audioBuffer);
            }
        }

        if (ws.State == WebSocketState.Open)
        {
            try
            {
                await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", CancellationToken.None);
            }
            catch
            {
                // 忽略关闭阶段的远端断开异常
            }
        }

        var mp3Bytes = audioBuffer.ToArray();
        if (mp3Bytes.Length == 0)
            throw new InvalidOperationException("Edge TTS returned empty audio stream.");

        return mp3Bytes;
    }

    private static async Task SendTextAsync(ClientWebSocket ws, string message, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
    }

    private static void ExtractAudioPayload(ReadOnlySpan<byte> frame, Stream target)
    {
        if (frame.Length < 2)
            return;

        var headerLength = BinaryPrimitives.ReadUInt16BigEndian(frame[..2]);
        var payloadOffset = 2 + headerLength;
        if (payloadOffset >= frame.Length)
            return;

        var headerText = Encoding.UTF8.GetString(frame.Slice(2, headerLength));
        if (!headerText.Contains("Path:audio", StringComparison.OrdinalIgnoreCase))
            return;

        target.Write(frame[payloadOffset..]);
    }

    private static string BuildSsml(string text, string voice, double speed, int pitch)
    {
        var safeVoice = string.IsNullOrWhiteSpace(voice) ? "en-US-AriaNeural" : voice.Trim();
        var ratePercent = (int)Math.Round((Math.Clamp(speed, 0.5, 2.0) - 1.0) * 100);
        var rateStr = ratePercent >= 0 ? $"+{ratePercent}%" : $"{ratePercent}%";
        var clampedPitch = Math.Clamp(pitch, -50, 50);
        var pitchStr = clampedPitch >= 0 ? $"+{clampedPitch}Hz" : $"{clampedPitch}Hz";
        var escapedText = SecurityElement.Escape(text) ?? string.Empty;

        return $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>" +
               $"<voice name='{safeVoice}'>" +
               $"<prosody pitch='{pitchStr}' rate='{rateStr}' volume='+0%'>{escapedText}</prosody>" +
               "</voice></speak>";
    }

    private static string GenerateSecMsGec()
    {
        var unixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var winSeconds = unixSeconds + WinEpochSeconds;
        winSeconds -= winSeconds % SecMsGecWindowSeconds;
        var ticks = winSeconds * 10_000_000L;

        var input = $"{ticks}{TrustedClientToken}";
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(input));
        return Convert.ToHexString(hash);
    }
}
