# 抖音連線優化工具

**Douyin Playback Helper** 是一款 Windows 桌面工具。影片卡住時，按「標記卡頓」就能把當下的時間、TCP 接收速率摘要和暫時封鎖數記在一起，方便事後對照。想進一步處理慢節點時，可以另行啟用自動避開。

**[下載 Windows x64 執行檔](https://github.com/bowang040/douyin-playback-helper/releases/download/v6.0.0/DouyinPlaybackHelper-v6.0.0-x64.exe)** · [發行紀錄與 SHA-256](https://github.com/bowang040/douyin-playback-helper/releases/latest) · [完整使用說明](使用說明.md) · [MIT 授權](LICENSE)

適用於 Windows 10／11 x64 與抖音電腦版。支援繁體中文、简体中文及 English。這是獨立開源專案，與抖音官方無關。

![v6 連線總覽，包含 60 秒速率走勢、卡頓與封鎖標記及節點明細。畫面使用模擬資料。](assets/overview.png)

## 第一次使用

1. 關閉舊版工具，開啟抖音電腦版，再執行下載的 EXE。若未自動找到抖音，在「設定」選取 `douyin.exe`。
2. 按「開始監看」並播放影片。一般權限可查看每個節點的握手延遲、抖動與成功次數。
3. 想看速率與即時往返時間（RTT），到「設定」選「管理員監看（不封鎖）」，核准 Windows 提示即可。走勢圖會區分尚未取樣、部分取樣和實測零流量。

### 播放時用迷你模式

按「迷你模式」可讓小窗保持在最上層。遇到卡頓時按「標記卡頓」，回到總覽後，把游標移到紫色標記上查看當時的速率。「即時紀錄」會保留最近的事件與標記摘要。

![使用模擬資料的 v6 迷你模式](assets/mini.png)

以上畫面使用模擬資料。影片預先緩衝時速率也可能下降，單靠 TCP 資料無法判斷播放是否卡頓。

## 自動避開如何運作

「自動避開慢節點」預設關閉。啟用後，只有在探測結果不良，且已有相同 IP 位址族、連線中且合格的替代節點時，工具才透過 Windows Filtering Platform 暫時阻擋指定抖音程式對該 IP 的 TCP 443 連線。抖音自行決定重試時使用的節點。

- **需要復原時**，按「解除暫時封鎖」即可解除規則，並暫停自動避開 30 秒。停止監看或退出工具也會解除規則。
- **適用範圍**限於可辨識的 TCP 443 連線。QUIC／UDP、加速器或代理通道內的實際播放節點可能無法辨識。工具無法保證改善播放。
- **資料與隱私**方面，監看會向觀察到的節點發起 TCP 握手。設定與學習紀錄留在本機 Windows 帳戶，工具不讀取影片內容。公開分享紀錄或截圖前，請遮蔽 IP、使用者名稱與個人路徑。

## 驗證下載檔

發行檔未加上程式碼簽章。在下載資料夾開啟 PowerShell，將下列指令輸出的雜湊值與該版本的 `SHA256SUMS.txt` 比對。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\DouyinPlaybackHelper-v6.0.0-x64.exe
```

## 從原始碼建置

使用 Windows 內建的 64 位元 .NET Framework C# 編譯器，不需安裝 NuGet 套件。在專案根目錄執行以下指令。

```powershell
.\tests\Run.ps1
.\Build.ps1
```

測試使用固定時間與模擬資料，不會連線至抖音或建立封鎖規則。預設建置檔名為 `抖音連線優化工具 v6.exe`，可用 `-OutputPath` 指定其他檔名。

| 程式位置 | 用途 |
| --- | --- |
| [PlaybackMonitor.cs](src/PlaybackMonitor.cs)、[NodeProbe.cs](src/NodeProbe.cs) | 排程、品質判定、複測與暫時避開 |
| [WindowsTcp.cs](src/WindowsTcp.cs)、[TcpStatistics.cs](src/TcpStatistics.cs) | 程式路徑、TCP 連線與速率取樣 |
| [FilterSession.cs](src/FilterSession.cs) | Windows 動態規則的建立與解除 |
| [Dashboard.cs](src/Dashboard.cs)、[DashboardInsights.cs](src/DashboardInsights.cs)、[DashboardTheme.cs](src/DashboardTheme.cs) | 介面配置、迷你模式、事件標記及圖表 |

歡迎透過 [Issues](https://github.com/bowang040/douyin-playback-helper/issues) 回報問題。請附上工具版本、Windows 版本、使用模式與重現步驟。提交程式碼前請先閱讀[貢獻指南](CONTRIBUTING.md)。
