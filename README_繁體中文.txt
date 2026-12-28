ThreeFinger Drag v0.4 — 第四階段：桌面工具封裝
=============================================

依你的實測手感排序 Smooth > Direct > Balanced，本版採用
Smooth 為首次啟動與 Restore defaults 的預設模式。
其他模式、v0.3 位移演算法與所有安全停止機制皆保留。

第一次啟動（在 Windows 10/11）
------------------------------
1. 完全結束 v0.1、v0.2、v0.3 以及 FastGestures。
2. 保留 Windows 觸控板三指滑動及點選都設為「無」。
3. 將整個 ZIP 解壓縮到固定資料夾（例如 D:\Tools\ThreeFingerDrag）。
4. 雙擊 Run-ThreeFingerDrag.cmd。
   首次會自動使用 Windows .NET Framework 內建的 csc.exe，
   編譯成 dist\ThreeFingerDrag.exe，並執行狀態機/濾波/設定檔自我測試。
   測試成功後才啟動 EXE。不需另裝 Visual Studio 或 .NET SDK。
5. 以後直接雙擊 dist\ThreeFingerDrag.exe 即可，
   不再需要 PowerShell、CMD、原始碼或再次編譯。EXE 仍使用
   Windows 內建的 .NET Framework（非跨平台自包含檔案）。
6. 確認預設 Motion mode = Smooth，勾選 Enable drag，開始使用。
   如果你已調整過本版設定，之後會使用你的上次設定，而不是每次
   強制改回 Smooth。

此交付是原始碼與一次性 Windows EXE 建置器，並非預編譯 EXE：
製作環境沒有 Windows 或可用 C# 編譯器，無法在此直接產出並驗證
Windows EXE。若編譯或自我測試失敗，視窗會顯示錯誤；請截圖回傳。
不要為此繞過公司的安全政策或關閉防護。程式未數位簽章，
請在你信任這份自建原始碼與一般使用者權限的情況下測試。

主要介面
--------
Enable drag：啟用或停用手勢，Ctrl+Alt+F10 全域緊急停止。
Motion mode：Smooth 預設；Direct、Balanced、Legacy v0.2 仍可選。
Speed %：55；Release ms：110；Threshold：18。
Uncoalesced moves 與 Lightweight diagnostics 預設啟用。
更改動作參數前請先停用拖曳；更改後設定自動儲存。
Show diagnostics：顯示先前的座標、觸控數、HID 封包等偵測介面。
Save report...：先停止拖曳，再儲存 TXT 診斷報告。
Restore defaults：停止拖曳並重設動作設定為 Smooth/55/110/18，
                   關閉 Start enabled，恢復 Close/minimize to tray；
                   不變更 Run at sign-in（保留你的啟動選擇）。

系統匣（工作列右下角，可能藏在 ^ 展開圖示中）
----------------------------------------------
- 預設勾選 Close/minimize to tray。
- 關閉（X）或最小化主視窗：隱藏主視窗，程式保持背景執行。
  若當下有模擬按鍵尚未釋放，先嘗試安全停止。
- 系統匣圖示雙擊或右鍵 Open settings：重新顯示設定。
- 右鍵 Enable drag / Disable drag：切換手勢（啟用會顯示確認）。
- Stop (Ctrl+Alt+F10)：停用並嘗試釋放模擬滑鼠按鍵。
- Exit ThreeFinger Drag：真正結束程式；正常退出會先釋放按鍵。
- 若取消 Close/minimize to tray，關閉視窗就是真正離開，
  最小化保留在工作列。
- 再次雙擊本版 EXE 會通知原本實例顯示設定，不會開第二個拖曳實例。
  早期版本不支援這個顯示訊息，因此升級前應先完全退出。

開機登入與自動啟用
------------------
兩個選項分開，預設皆未啟用：
Run at sign-in：勾選並確認，在你登入 Windows 時自動啟動至系統匣。
  只寫入目前使用者 HKCU\Software\Microsoft\Windows\CurrentVersion\Run
  的 ThreeFingerDrag 值，不使用系統管理員權限。
  請先將 EXE 放到日後固定的資料夾再啟用，否則移動後捷徑失效。
  若顯示 old path，取消勾選再重新勾選以更新路徑。
Start enabled：勾選並確認後，下次啟動會直接啟用拖曳，不再每次詢問；
  請先確定三指原生手勢已設為無，且你確實需要此行為。
  若觸控板/緊急快捷鍵未準備好，會保持停用，要手動啟用。
  Windows 鎖定、顯示配置變動、錯誤等安全停止後不會自動重啟拖曳。
正常關閉不會新增或更改登入的啟動設定。
想取消自動啟動：取消 Run at sign-in，或者雙擊 Remove-Startup.cmd
並按 Y，只移除 ThreeFingerDrag 的啟動登錄值。

設定儲存
--------
%LOCALAPPDATA%\ThreeFingerDrag\settings.xml
儲存模式、速度、釋放延遲、門檻、診斷選項、關閉至系統匣、
Start enabled。開機登入選項以實際登錄值為準。
設定檔只存在本機，程式不連網、不自動上傳診斷資料。
若設定損毀，會回到安全預設（Smooth、拖曳預設停用）。

建議驗收
--------
A. 第一次開啟，確認 Smooth 預設與原本 v0.3 相同手感。
B. 修改 Speed 等，再關閉（從系統匣 Exit）及重新啟動，
   確認設定保留。
C. 啟用後點 X / 最小化，確認仍能拖曳記事本。
D. 從系統匣雙擊圖示重新開啟設定、用 STOP 或 Ctrl+Alt+F10 停止。
E. 用系統匣 Exit 離開，確認工作列圖示消失、拖曳停止。
F. 如需開機啟動，勾 Run at sign-in；登入後確認圖示。
   想登入後立即拖曳，再額外勾 Start enabled。
G. 可用 Show diagnostics / Save report... 檢查觸控數與輸入失敗資訊。

移除與限制
----------
移除前先取消 Run at sign-in 或執行 Remove-Startup.cmd，
再從系統匣 Exit，刪除解壓縮資料夾。若要清除個人設定，可另外
刪除 %LOCALAPPDATA%\ThreeFingerDrag\settings.xml。
不需卸載驅動或服務，沒有安裝常駐服務。
SendInput 受 Windows 權限限制，無法保證控制管理員視窗或安全桌面。
強制終止程式、系統凍結或 UAC 等情境無法保證釋放模擬按鍵。
若異常先 Ctrl+Alt+F10，回到一般桌面，必要時實際按一次滑鼠主鍵。
已沿用使用者驗證的 v0.3 Smooth 演算法，並做來源結構檢查、
封裝檢查及建置腳本/內建測試準備；此次尚未在 Windows 實際編譯、
重啟或驗證系統匣、登入啟動與設定儲存的操作。
