# 看抖音會卡頓？試試抖音連線優化工具

**抖音電腦版播到一半卡住、一直轉圈，或滑到下一支影片要等很久？** 如果卡頓和連線節點過慢有關，這款 Windows 工具能幫你自動找出慢節點，並在有可用替代節點時暫時避開，讓抖音有機會改用較快的連線。

**[下載 Windows x64 執行檔](https://github.com/bowang040/douyin-playback-helper/releases/download/v6.0.0/DouyinPlaybackHelper-v6.0.0-x64.exe)** · [發行紀錄與 SHA-256](https://github.com/bowang040/douyin-playback-helper/releases/latest) · [完整使用說明](使用說明.md) · [MIT 授權](LICENSE)

## 想改善卡頓，這樣開就好

1. **先開抖音電腦版**，再執行下載的 EXE。若工具找不到抖音，到「設定」選取 `douyin.exe`。
2. 在「設定」勾選 **「自動避開慢節點」**，依提示以同一帳戶核准 Windows 管理員權限。這項功能預設關閉。
3. 看到 **「監看中 · 自動避開已啟用」** 就可以回去看影片。也可以按「背景運行」，讓工具在通知區域繼續工作。

**不用自己挑 IP，也不用按「標記卡頓」。** 啟用後工具會自動探測、判斷和解除暫時封鎖。若播放反而變差，按「解除暫時封鎖」或停止監看即可。

適用於 Windows 10／11 x64 與抖音電腦版。支援繁體中文、简体中文及 English。Douyin Playback Helper 是獨立開源專案，與抖音官方無關。

![v6 連線總覽，包含 60 秒速率走勢、卡頓與封鎖標記及節點明細。畫面使用模擬資料。](assets/overview.png)

## 只想檢查連線，不啟用自動避開

- 按「開始監看」並播放影片。一般權限可查看每個節點的握手延遲、抖動與成功次數。
- 想看速率與即時往返時間（RTT），到「設定」選「管理員監看（不封鎖）」，核准 Windows 提示即可。走勢圖會區分尚未取樣、部分取樣和實測零流量。

### 需要對照卡頓時間時，可用迷你模式記錄

「迷你模式」讓小窗保持在最上層。想事後檢查影片卡住時的連線狀況，才需要按「標記卡頓」。它會在走勢圖上留下紫色標記，並把時間與速率摘要寫入即時紀錄。標記不會觸發或改變自動避開的判斷。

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
