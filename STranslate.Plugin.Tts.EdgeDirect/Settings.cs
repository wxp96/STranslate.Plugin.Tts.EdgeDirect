namespace STranslate.Plugin.Tts.EdgeDirect;

public enum TtsEngineMode
{
    EdgeDirectWithFallback = 0,
    EdgeDirectOnly = 1,
    WindowsOfflineOnly = 2
}

public class Settings
{
    public TtsEngineMode Mode { get; set; } = TtsEngineMode.EdgeDirectWithFallback;

    public string EnglishVoice { get; set; } = "en-US-AriaNeural";

    public string ChineseVoice { get; set; } = "zh-CN-XiaoxiaoNeural";

    public bool AutoSwitchVoiceByLanguage { get; set; } = true;

    /// <summary>
    /// 语速倍率 (0.5 - 2.0)
    /// </summary>
    public double Speed { get; set; } = 1.0;

    /// <summary>
    /// 音调偏移 (-50 到 +50 Hz)
    /// </summary>
    public int Pitch { get; set; } = 0;

    /// <summary>
    /// Edge 直连超时时间（秒）
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Windows 离线语音名称（留空则按语言自动选择）
    /// </summary>
    public string WindowsVoiceName { get; set; } = string.Empty;
}
