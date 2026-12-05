# STranslate.Plugin.Tts.EdgeDirect

免费直连微软 Edge 语音合成（WebSocket）插件，内置 **Windows 原生离线语音（System.Speech）** 自动兜底。

## 特性
- **模式 1（默认主力）**：直连微软 Edge 大声朗读协议，无需第三方中转站，免费高音质 MP3。
- **模式 2（离线兜底）**：当无网络或 Edge 超时/异常时自动切换 Windows 本地离线语音（PCM WAV），永不失声。
- **中英文自动切换音色**：检测到中文自动使用中文音色，英文自动使用英文音色。
- **并发防重入**：连续点击朗读时自动取消前一次播放。

## 本地打包 `.spkg`（Windows / .NET 10 SDK）
```powershell
dotnet build STranslate.Plugin.Tts.EdgeDirect/STranslate.Plugin.Tts.EdgeDirect.csproj -c Release
```
产物位于：`.artifacts/plugins/STranslate.Plugin.Tts.EdgeDirect.spkg`，直接拖入 STranslate 插件页即可安装。

## 自动发布
初始化独立 Git 仓库推送到 GitHub 后，打 `v*` 标签即可由 GitHub Actions 自动构建并发布 `.spkg`：
```bash
git tag v1.0.0
git push origin v1.0.0
```
