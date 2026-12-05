using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace STranslate.Plugin.Tts.EdgeDirect.ViewModel;

public record EngineModeOption(TtsEngineMode Mode, string DisplayName);

public partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly IPluginContext _context;
    private readonly Settings _settings;

    public ObservableCollection<EngineModeOption> ModeOptions { get; } = [];

    public ObservableCollection<string> EnglishVoicePresets { get; } =
    [
        "en-US-AriaNeural",
        "en-US-JennyNeural",
        "en-US-GuyNeural",
        "en-US-AndrewNeural",
        "en-US-AvaNeural",
        "en-GB-SoniaNeural",
        "en-GB-RyanNeural"
    ];

    public ObservableCollection<string> ChineseVoicePresets { get; } =
    [
        "zh-CN-XiaoxiaoNeural",
        "zh-CN-YunxiNeural",
        "zh-CN-YunjianNeural",
        "zh-CN-XiaoyiNeural",
        "zh-CN-YunyangNeural",
        "zh-TW-HsiaoChenNeural",
        "zh-HK-HiuMaanNeural"
    ];

    public ObservableCollection<string> WindowsVoices { get; } = [];

    [ObservableProperty]
    public partial TtsEngineMode Mode { get; set; }

    [ObservableProperty]
    public partial string EnglishVoice { get; set; }

    [ObservableProperty]
    public partial string ChineseVoice { get; set; }

    [ObservableProperty]
    public partial bool AutoSwitchVoiceByLanguage { get; set; }

    [ObservableProperty]
    public partial double Speed { get; set; }

    [ObservableProperty]
    public partial int Pitch { get; set; }

    [ObservableProperty]
    public partial int TimeoutSeconds { get; set; }

    [ObservableProperty]
    public partial string WindowsVoiceName { get; set; }

    public SettingsViewModel(IPluginContext context, Settings settings)
    {
        _context = context;
        _settings = settings;

        ModeOptions.Add(new EngineModeOption(
            TtsEngineMode.EdgeDirectWithFallback,
            ResolveLabel("STranslate_Plugin_Tts_EdgeDirect_Mode_Fallback", "Edge 直连（失败自动切 Windows 离线）")));
        ModeOptions.Add(new EngineModeOption(
            TtsEngineMode.EdgeDirectOnly,
            ResolveLabel("STranslate_Plugin_Tts_EdgeDirect_Mode_EdgeOnly", "仅 Edge 直连")));
        ModeOptions.Add(new EngineModeOption(
            TtsEngineMode.WindowsOfflineOnly,
            ResolveLabel("STranslate_Plugin_Tts_EdgeDirect_Mode_WindowsOnly", "仅 Windows 原生离线")));

        WindowsVoices.Add(string.Empty);
        foreach (var voice in WindowsOfflineTtsClient.GetInstalledVoiceNames())
        {
            WindowsVoices.Add(voice);
        }

        Mode = settings.Mode;
        EnglishVoice = settings.EnglishVoice;
        ChineseVoice = settings.ChineseVoice;
        AutoSwitchVoiceByLanguage = settings.AutoSwitchVoiceByLanguage;
        Speed = settings.Speed;
        Pitch = settings.Pitch;
        TimeoutSeconds = settings.TimeoutSeconds;
        WindowsVoiceName = settings.WindowsVoiceName;

        PropertyChanged += OnPropertyChanged;
    }

    private string ResolveLabel(string key, string fallback)
    {
        var translated = _context.GetTranslation(key);
        return string.IsNullOrWhiteSpace(translated) || translated == key ? fallback : translated;
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Mode):
                _settings.Mode = Mode;
                break;
            case nameof(EnglishVoice):
                _settings.EnglishVoice = EnglishVoice;
                break;
            case nameof(ChineseVoice):
                _settings.ChineseVoice = ChineseVoice;
                break;
            case nameof(AutoSwitchVoiceByLanguage):
                _settings.AutoSwitchVoiceByLanguage = AutoSwitchVoiceByLanguage;
                break;
            case nameof(Speed):
                _settings.Speed = Math.Round(Speed, 1);
                break;
            case nameof(Pitch):
                _settings.Pitch = Pitch;
                break;
            case nameof(TimeoutSeconds):
                _settings.TimeoutSeconds = Math.Clamp(TimeoutSeconds, 3, 60);
                break;
            case nameof(WindowsVoiceName):
                _settings.WindowsVoiceName = WindowsVoiceName;
                break;
        }

        _context.SaveSettingStorage<Settings>();
    }

    public void Dispose()
    {
        PropertyChanged -= OnPropertyChanged;
    }
}
