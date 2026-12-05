using System.IO;
using System.Speech.Synthesis;

namespace STranslate.Plugin.Tts.EdgeDirect;

/// <summary>
/// Windows 原生离线语音合成（System.Speech），输出标准 PCM WAV 字节流，零网络依赖。
/// </summary>
internal static class WindowsOfflineTtsClient
{
    public static List<string> GetInstalledVoiceNames()
    {
        try
        {
            using var synthesizer = new SpeechSynthesizer();
            return synthesizer.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => v.VoiceInfo.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public static async Task<byte[]> SynthesizeWavAsync(
        string text,
        double speed,
        string? preferredVoiceName,
        bool preferChinese,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        cancellationToken.ThrowIfCancellationRequested();

        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = Task.Run(() =>
        {
            try
            {
                using var synthesizer = new SpeechSynthesizer();
                using var wavStream = new MemoryStream();

                SelectBestVoice(synthesizer, preferredVoiceName, preferChinese);
                synthesizer.Rate = MapSpeedToRate(speed);
                synthesizer.Volume = 100;
                synthesizer.SetOutputToWaveStream(wavStream);

                using var reg = cancellationToken.Register(() =>
                {
                    try
                    {
                        synthesizer.SpeakAsyncCancelAll();
                    }
                    catch
                    {
                        // 忽略取消时的竞态异常
                    }
                });

                synthesizer.Speak(text);
                cancellationToken.ThrowIfCancellationRequested();

                var wavBytes = wavStream.ToArray();
                if (wavBytes.Length == 0)
                    throw new InvalidOperationException("Windows offline TTS produced empty audio.");

                tcs.TrySetResult(wavBytes);
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        }, cancellationToken);

        return await tcs.Task;
    }

    private static void SelectBestVoice(SpeechSynthesizer synthesizer, string? preferredVoiceName, bool preferChinese)
    {
        var installed = synthesizer.GetInstalledVoices().Where(v => v.Enabled).ToList();
        if (installed.Count == 0)
            return;

        if (!string.IsNullOrWhiteSpace(preferredVoiceName))
        {
            var exact = installed.FirstOrDefault(v =>
                v.VoiceInfo.Name.Equals(preferredVoiceName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (exact != null)
            {
                synthesizer.SelectVoice(exact.VoiceInfo.Name);
                return;
            }
        }

        var culturePrefix = preferChinese ? "zh" : "en";
        var matched = installed.FirstOrDefault(v =>
            v.VoiceInfo.Culture.Name.StartsWith(culturePrefix, StringComparison.OrdinalIgnoreCase));
        if (matched != null)
        {
            synthesizer.SelectVoice(matched.VoiceInfo.Name);
        }
    }

    private static int MapSpeedToRate(double speed)
    {
        // System.Speech Rate 范围是 -10 到 +10，0 为正常语速
        return (int)Math.Clamp(Math.Round((speed - 1.0) * 6.0), -10, 10);
    }
}
