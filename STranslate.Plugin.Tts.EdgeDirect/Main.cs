using Microsoft.Extensions.Logging;
using STranslate.Plugin.Tts.EdgeDirect.View;
using STranslate.Plugin.Tts.EdgeDirect.ViewModel;
using System.Windows.Controls;

namespace STranslate.Plugin.Tts.EdgeDirect;

public class Main : ITtsPlugin
{
    private readonly SemaphoreSlim _playLock = new(1, 1);
    private CancellationTokenSource? _activePlayCts;
    private Control? _settingUi;
    private SettingsViewModel? _viewModel;
    private Settings Settings { get; set; } = null!;
    private IPluginContext Context { get; set; } = null!;

    public Control GetSettingUI()
    {
        _viewModel ??= new SettingsViewModel(Context, Settings);
        _settingUi ??= new SettingsView { DataContext = _viewModel };
        return _settingUi;
    }

    public void Init(IPluginContext context)
    {
        Context = context;
        Settings = context.LoadSettingStorage<Settings>();
    }

    public void Dispose()
    {
        CancelActivePlayback();
        _playLock.Dispose();
        _viewModel?.Dispose();
    }

    public async Task PlayAudioAsync(string text, CancellationToken cancellationToken = default)
    {
        var trimmed = text.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            return;

        // 取消上一次仍在进行的朗读，避免 AudioPlayer 并发重入
        CancelActivePlayback();
        var currentCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _activePlayCts = currentCts;
        var ct = currentCts.Token;

        await _playLock.WaitAsync(ct);
        try
        {
            var isChinese = ContainsChinese(trimmed);
            var audioBytes = await SynthesizeAudioAsync(trimmed, isChinese, ct);
            if (audioBytes.Length == 0)
                return;

            await Context.AudioPlayer.PlayAsync(audioBytes, ct);
        }
        finally
        {
            if (ReferenceEquals(_activePlayCts, currentCts))
                _activePlayCts = null;
            currentCts.Dispose();
            _playLock.Release();
        }
    }

    private async Task<byte[]> SynthesizeAudioAsync(string text, bool isChinese, CancellationToken ct)
    {
        if (Settings.Mode == TtsEngineMode.WindowsOfflineOnly)
        {
            return await WindowsOfflineTtsClient.SynthesizeWavAsync(
                text,
                Settings.Speed,
                Settings.WindowsVoiceName,
                isChinese,
                ct);
        }

        var edgeVoice = ResolveEdgeVoice(isChinese);
        try
        {
            return await EdgeTtsClient.SynthesizeMp3Async(
                text,
                edgeVoice,
                Settings.Speed,
                Settings.Pitch,
                Settings.TimeoutSeconds,
                ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (Settings.Mode == TtsEngineMode.EdgeDirectWithFallback)
        {
            Context.Logger.LogWarning(ex, "Edge Direct TTS failed; falling back to Windows offline speech.");
            return await WindowsOfflineTtsClient.SynthesizeWavAsync(
                text,
                Settings.Speed,
                Settings.WindowsVoiceName,
                isChinese,
                ct);
        }
    }

    private string ResolveEdgeVoice(bool isChinese)
    {
        if (!Settings.AutoSwitchVoiceByLanguage)
            return string.IsNullOrWhiteSpace(Settings.EnglishVoice) ? "en-US-AriaNeural" : Settings.EnglishVoice;

        return isChinese
            ? (string.IsNullOrWhiteSpace(Settings.ChineseVoice) ? "zh-CN-XiaoxiaoNeural" : Settings.ChineseVoice)
            : (string.IsNullOrWhiteSpace(Settings.EnglishVoice) ? "en-US-AriaNeural" : Settings.EnglishVoice);
    }

    private void CancelActivePlayback()
    {
        try
        {
            _activePlayCts?.Cancel();
        }
        catch
        {
            // 忽略已释放 CTS 的取消异常
        }
    }

    private static bool ContainsChinese(string text)
    {
        foreach (var ch in text)
        {
            if (ch is >= '\u4E00' and <= '\u9FFF' or >= '\u3400' and <= '\u4DBF')
                return true;
        }

        return false;
    }
}
