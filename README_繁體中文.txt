ThreeFinger Drag v0.4.8 — 個別手指 X 軸異常位移修正
===================================================

基於 v0.4.7 原始碼及 2026-12-29 19:06:27 的實測 Report。
Gesture 12 中兩根手指的 X 位移突然擴大約 8 倍，另一根仍正常。
原先要求三根手指同時符合異常特徵，未能校正這種混合位移。

主要修改：
1. 保留原本全三指 x8 / 邊界裁切校正，新增一指或兩指混合 x8 校正。
   只除以 8 符合特徵的個別手指，其餘保持原始位移，再取平均。
   X 軸限定相同方向、8 的整數倍、至少一根正常參照手指、修正後
   三指位移比例相近及最近掃描速度一致；不符合或多解時不猜測。
   混合校正只適用原有裝置 04F3:31C0 v2、14-byte report、scale=1、
   非 Legacy、原本的起始／接續校正窗口；保留 burst 上限。
   混合校正不啟用於邊界裁切；不改 Y 軸、速度、Soft Start 或設定。
2. 保留 v0.4.7 的 RELEASE 0–1000ms、接續拖曳、座標基準更新、
   緩起步、休眠恢復、資源管理及安全的 Mouse UP 機制。
   不修改使用者設定、不修改驅動程式，不全域限制滑鼠速度。
3. Report 新增 mixed frames、mixed corrected contacts。
   Trace 新增 x_contacts (ID:該幀原始 X 位移，按遮罩位元順序)、
   xfix_mask (1/2/4 對應各手指，7 為原本全指／邊界校正)、
   xfix_kind (mixed / full_or_edge / none)。
   可辨識不同手指的修正狀況。診斷只在校正窗口內附加這些欄位；
   Trace 預設關閉，儲存 Report 時才寫入檔案。

數值重播（尚非實機測試）：
- Gesture 12 異常五幀，原始平均 X 位移：
  130.33 / 134.33 / 111.67 / 118.33 / 128.00
- 依新混合校正規則：23.00 / 24.67 / 20.67 / 20.33 / 20.67
- 原來的單幀滑鼠輸出最高 128 px；上述數值為 gain/filter 前
  正規化座標位移，不能直接視為新版實測滑鼠輸出。
- 新增 C# 自我測試：實際五幀、左右方向、六種混合遮罩、
  全指／混合切換、正常參照手指本身為 8 的倍數、無歷史／不合法
  scan interval／對角線／反方向／邊界排除、burst 上限及 reset、
  接續拖曳混合校正與 Mouse DOWN 單次保持。
- 本環境已通過獨立 Python 數值模型重播、原始碼括號及 XML 檢查。
  此環境沒有 C# 編譯器與 Windows 觸控板，未執行 C# 自我測試；
  請使用下方 Build-EXE.cmd 進行真正的編譯和自我測試。
  混合校正屬裝置限定啟發式規則，仍需實機確認是否誤判，
  不保證覆蓋所有可能的加速型態。

安裝與實機驗證：
1. 從系統匣 Exit ThreeFinger Drag 完全退出舊版。
2. 解壓縮本版至新資料夾，執行 Build-EXE.cmd。
   只有編譯與內建自我測試成功才會產生 dist\ThreeFingerDrag.exe。
3. 備份舊 EXE，替換原固定路徑，確認視窗標題 v0.4.8。
4. 建議先用您 v0.4.7 Report 的相同設定：
   Smooth / 95% Speed / 180ms Release / Threshold 10、
   Soft Start、X-axis correction、Lightweight diagnostics 啟用，
   Uncoalesced moves 關閉。先不要同時改動其他設定。
5. 測試新拖曳的左右方向、慢速／快速與斜向，再測試 Release 350ms、
   多次離開並重新放上三指；應保持原拖曳、不出現跳動，逾時放開。
6. 若仍異常：停用拖曳、勾選 Trace start/resume (test)、重新啟用，
   重現後立即 Save report... 並提供 ThreeFingerDrag-v048-report.txt。
   請註記方向、Release MS 及是首次拖曳還是接續時發生。
   若正常快速滑動反而被減速，也請提供 Report。
7. 若新版不符預期，可暫時關閉 X-axis correction 或還原舊 EXE。

v0.4.7 Report 中 Private Bytes/Handle 數增長列為獨立觀察項目，
本版未針對它調整資源管理，尚未確認有記憶體洩漏。

以下為歷史版本說明，版本名稱與報告檔名請以本版為準。

ThreeFinger Drag v0.4.7 — 接續拖曳穩定性優化
===================================================

本版基於 v0.4.6 原始碼及 2026-12-29 的實測診斷報告。
針對三指離開觸控板、在 Release MS 期間重新放上三指後，
拖曳檔案時突然加速的問題。

主要修改：
1. 修正接續拖曳後 X-axis correction 被停用的程式路徑。
   v0.4.6 接續時將 onsetAt 設為 -1，Dragging 狀態的 X 軸校正
   只允許 onsetAt >= 0 的前 250ms，導致接續後永遠不進入校正。
   v0.4.7 在接續後首次非零位移時重新啟動 250ms 校正窗口，
   手指靜止期間不消耗窗口；保留原裝置限定、8 倍異常識別條件、
   原始座標基準及既有安全門檻，不做全域除以 8 或永久降速。
2. 保留同一個 Mouse DOWN，重新讀取實際游標位置並更新三指座標基準。
   第一個接續 Frame 不注入位移；清除舊的位移、濾波殘值與校正歷史，
   取消原釋放期限。逾時才回到新的拖曳流程。
3. 如果 Soft Start 已開啟，接續後第一次非零位移也有短暫緩起步：
   初始輸入位移最多 4 pixel，接著約 28ms 恢復原速度，不套用
   原本的起拖 Threshold，不補送被消耗的位移。
   Soft Start 關閉或 Legacy 模式，不使用這項緩起步。
4. Release MS 設定範圍由 0–350 擴大至 0–1000ms，
   每次箭頭調整 10ms，已儲存的設定值與預設 110ms 均不變。
5. Trace start (test) 改名為 Trace start/resume (test)，
   可診斷首次 DOWN、RESUME（接續），以及延後開始的 RESUME_MOTION。
   最近 12 個事件共用上限，每個最多 256 列，滾動前史最多 128 列；
   記錄事件前約 200ms、事件／開始移動後約 250ms。
   包含觸點、時間、原始位移、校正、濾波結果、游標與絕對目標位置、
   接續時的剩餘寬限時間。Report 新增 drag continuations 計數。
   Trace 預設關閉，只在重現異常時短暫開啟；因每幀會取得游標快照，
   開啟時可能增加額外負荷。只有 Save report... 才寫出檔案。
6. 保留 v0.4.6 的緩衝區重用、輕量診斷、動態 Timer、資源釋放，
   休眠／解鎖自動恢復與安全釋放政策。未變更 Windows 驅動。

安裝與驗證：
1. 從系統匣 Exit ThreeFinger Drag 完全退出舊版。
2. 解壓縮本版至獨立資料夾，執行 Build-EXE.cmd。
   該腳本編譯並執行自我測試，成功才產生 dist\ThreeFingerDrag.exe。
3. 備份原 EXE，再使用新 EXE 替換原固定路徑。
   開啟程式確認標題 v0.4.7；原個人設定仍保留。
4. 建議依本次 Report 的設定開始對照測試：
   Smooth、Speed 95%、Threshold 10、Release 350ms，
   Soft Start／X-axis correction／Lightweight diagnostics 開啟，
   Uncoalesced moves 關閉。先不要改變其他參數。
5. 使用測試檔案拖曳，離開並重新放上三指，連續接續 5–10 次；
   測試左、右、上下、斜向、低速／快速，等待逾時應正常放下。
   若 350ms 已穩定，再分別測試 500、700、1000ms。
   注意 1000ms 表示最後一次放手後約一秒才結束拖曳。
6. 如仍加速，停用、勾選 Trace start/resume (test)，重新啟用，
   立即重現並 Save report...，提供 ThreeFingerDrag-v047-report.txt。
   請註記當時方向及 Release MS。存檔會停用拖曳。
   平時請把 Trace 關閉。

測試及限制：
- 新增 C# 自我測試：左右方向 x8 校正重啟、靜止超過 250ms 後再移動、
  1000ms 接續及逾時、20 次連續接續只留一組 DOWN/UP、
  接續緩起步、Legacy／Soft Start 關閉、Reanchor 失敗安全釋放、
  診斷開啟不影響輸出、延遲接續運動 trace、設定讀寫及上限驗證。
- 原有 20,000 次手勢壓力測試及休眠、資源與位移自我測試維持。
- 本環境已完成原始碼差異與括號／XML 檢查，以及獨立數值模型
  驗證左右 x8 和四種模式的緩起步。這不是 C# 編譯或執行結果。
- 本環境沒有 .NET/C# 編譯器及 Windows 觸控板；
  請以 Windows Build-EXE.cmd 的自我測試與實際拖曳驗證為準。
  本版修正了已確認的軟體缺陷，但不能保證所有硬體加速現象已根除。

以下為歷史版本說明，版本名稱與報告檔名請以本版為準。

ThreeFinger Drag v0.4.6 — 效能與資源管理優化
===================================================

重點：改善長時間使用後卡頓的可能因素，並收集可用來定位問題的指標。
以 v0.4.5 為基礎，不改 Smooth、Soft Start、X 軸校正、速度、
延遲和門檻設定；保留休眠與解鎖後自動恢復功能。

減少高頻輸入配置：
- HID 封包 Buffer、觸點解析／合併／顯示 List、ID 集合及拖曳座標容器重複使用。
- Contact 改為 struct，減少逐觸點物件分配；在常用輸入路徑改用迴圈。
- SendInput 使用固定單筆陣列，而非每次重建；不合併、丟棄或限速拖曳輸出。
- Lightweight diagnostics 開啟時，無論拖曳啟用與否，
  原始報告仍取樣 1/8、完整 Frame 仍取樣 1/4，完整運算不受限。
  關閉 Lightweight diagnostics 可保留全量診斷；日常使用建議開啟。

Timer（標稱間隔，不代表實際 CPU 降幅）：
- 起拖、拖曳、按鍵釋放重試、等待自動恢復：25ms（原本設定）。
- 無手勢／無待釋放按鍵時：設定視窗顯示 100ms、系統匣背景 250ms。
- Raw Input 仍由 Windows 訊息觸發，並非靠 Timer 輪詢；不降低拖曳取樣頻率。
- 正常關閉與已建立視窗的異常退出共享可重複呼叫的資源清理；
  強制終止或 Windows 無法接收模擬 Mouse UP 時仍無法保證按鍵正常釋放。

長時間效能診斷：
- Save report... 包含程式初始樣本、近期最多 120 筆週期樣本（約 1 分鐘，
  若正在拖曳或恢復則延後），及儲存對話框前的資源快照。
- 管理式記憶體估計量、Private Bytes、Working Set、GC 0/1/2 次數、
  Process Handle、GDI/USER 物件數、原始輸入處理平均／最大時間、
  大於 7ms 或 16ms 的 WM_INPUT 處理次數。
- WM_INPUT 處理耗時不是 Windows 訊息排隊延遲、實際滑鼠輸出延遲或視窗渲染時間；
  GC 次數與記憶體升降也不能單獨證明 Memory Leak。
- 診斷保存在有上限的記憶體中，僅點 Save report... 時寫出；
  沒有強制 GC、背景寫檔或外部傳輸。

安裝：
1. 從系統匣 Exit ThreeFinger Drag 完全退出舊版。
2. 解壓縮本版至獨立資料夾，執行 Build-EXE.cmd。成功後產生 dist\ThreeFingerDrag.exe。
   建置時會執行既有安全及位移自我測試、新增的 Timer 與計數測試、
   以及以假滑鼠重複 20,000 次手勢的自我測試；不注入真實滑鼠輸入。
3. 備份舊 EXE，再複製至先前固定路徑。原有個人設定與啟動路徑通常保留。
4. 使用原本已確認的 Smooth、速度 80%／Release 110ms／Threshold 10、
   Soft Start、Lightweight diagnostics、X-axis correction 開啟，
   Uncoalesced moves 及 Trace start (test) 關閉；保持 Auto-resume 開啟。
5. 對比初次啟動、使用 30~60 分鐘及數小時後的體感。
6. 若卡頓，先測試單指，再直接 Save report...（儲存會停用拖曳），
   不要先重啟程式。之後重新 Enable，如仍卡頓再退出並重開。
   請提供本版診斷檔及何時開始卡頓的描述。

驗證：源碼靜態檢查、兩份先前診斷的 944 筆位移等價性重算、
100,000 筆隨機混合觸點報告的 Python 模型對照皆通過。
上述並非 Windows C# 編譯、原生 HID 或實機效能測試。
本環境沒有 Windows 編譯器；須在你的電腦執行建置及實測。
未保證 Memory Leak 或長時間卡頓已完全解決。

以下為歷史版本說明，版本名稱與報告檔名請以上述為準。

ThreeFinger Drag v0.4.5 — 快速水平拖曳校正
===================================================

以 v0.4.4 為基礎，保留休眠、解鎖自動恢復及原有設定。
本版針對 04F3:31C0 v2 的快速水平位移異常：
- 將 X 軸異常判斷的平均位移上限由 320 提升至 550，
  仍遵守原控制器的突發跳躍安全門檻。
- 爆發段已確認後，允許到達硬體 X 邊界 (0 或 3880)
  的手指位移被截斷；起始判斷仍要求三指同方向 8 倍數特徵。
- 其他裝置、Legacy、Y 軸、Smooth、Soft Start、速度及
  休眠恢復邏輯維持不變。不是全域降速，也不修改驅動。

安裝：完全退出舊版，解壓縮後執行 Build-EXE.cmd，
確認編譯與自我測試成功，備份舊 EXE 後替換原固定路徑的 EXE。
首次測試請保留 Smooth、Speed 80%、Release 110ms、
Threshold 10、Soft Start 開啟、Uncoalesced moves 關閉，
X-axis correction 開啟。測試快速向左、向右、上下、慢速及喚醒後拖曳。
如有異常，停用後勾選 Trace start (test)，再啟用、
重現後 Save report... 並提供本版診斷報告。

離線回放：以相同規則及兩份實測 HID 座標重算，
v0.4.4 報告 29 筆疑似異常位移，舊規則 8 筆、新規則 29 筆；
v0.4.2 報告的 29 筆校正結果保持一致。
本版為來源碼與建置工具，實際 Windows 編譯及觸控板手感仍需實測。

以下為舊版歷史說明；版本名稱及報告檔名以目前版本為準。

ThreeFinger Drag v0.4.4 — 睡眠／解鎖後自動恢復
===================================================

由 v0.4.3 升級，本版僅調整應用程式生命週期與安全恢復狀態，
保留 Smooth、Soft Start、X 軸校正、速度、門檻及其他拖曳運算。

新增 Auto-resume after sleep/unlock（預設勾選，自動保存）：
- 僅在睡眠／休眠／鎖定前拖曳已啟用時，記住恢復需求並釋放按鍵。
- 睡眠與鎖定／連線等狀態獨立追蹤；所有阻擋解除後，等待約 0.9 秒。
- 確認一般桌面、工作階段通知、緊急停止快捷鍵、Raw Input
  登記及原觸控板介面正常後，重新啟用（最長檢查 30 秒）。
- 恢復後須收到一筆新的全部手指離開的完整 HID frame 才能拖曳。
  若初次拖曳沒有反應，抬起所有手指再試一次即可，不必操作系統匣。
- 手動停用、STOP、Ctrl+Alt+F10、關閉恢復選項、登出、退出、
  釋放失敗、異常輸入或逾時皆不會自行重新啟用。
- 在等待期間，系統匣選項可使用 Cancel auto-resume 取消。
- 不會以管理員權限自行提升或改寫 Windows 自動啟動機制。

升級及測試：
1. 完全結束舊版（系統匣右鍵 Exit ThreeFinger Drag）。
2. 解壓新版到另一個資料夾；雙擊 Build-EXE.cmd，
   編譯及內建自我測試成功後產生 dist\ThreeFingerDrag.exe。
3. 先備份舊 EXE，再複製至原先固定的完整路徑，
   如 C:\工具\ThreeFingerDrag_v0.4\ThreeFingerDrag.exe。
   保留原有個人設定；同一路徑通常不需重新設定 Run at sign-in。
   若顯示 old path，取消勾選後重新勾選即可。
4. 啟動 v0.4.4，確認 Auto-resume after sleep/unlock 已勾選，
   並啟用 Enable drag；先測快速左右拖曳以確認 v0.4.3 手感。
5. 使用 Win+L 鎖定後登入，等約 1~2 秒，確認拖曳恢復。
   若仍在等待抬起手指，可全部抬起再試。
6. 測睡眠、休眠後喚醒（含需要解鎖的狀況）。
7. 先手動停用，重做上述測試，應維持停用。
8. 測試關閉 Auto-resume 選項、緊急停止快捷鍵與系統匣取消。
   若異常，按 Save report... 並提供 ThreeFingerDrag-v044-report.txt；
   報告記錄恢復次數、前置狀態、事件與錯誤。

限制：如果 Windows 未送出預期通知、裝置介面無法確認、
釋放失敗或程式被強制終止，會保持停用而非冒險模擬滑鼠。
本版仍是 Windows 原始碼＋建置工具，尚未在實體 Windows 編譯
或測試睡眠喚醒；須由你的筆電實測。

以下保留 v0.4.3 的 X 軸位移校正及原有功能說明：

ThreeFinger Drag v0.4.3 — X 軸位移異常校正版
================================================

本版以 v0.4.2 診斷版（已修正 CS0136 編譯命名衝突）為基礎。
之前的 12 組手勢診斷中，7 組水平拖曳有 29 筆異常位移，
異常時三指各自的 X 軸差值均為 8 的倍數，Y 軸無同類異常。
這是可辨識的輸入特徵，尚不能確定是韌體、驅動或其他底層原因，
故本版採用可關閉的裝置特定校正，不更改驅動、不全域改變速度。

X-axis correction（預設勾選）：
- 僅在 VID 04F3、PID 31C0、裝置版本 2、14 字節輸入報告、
  X 座標比例為 1，並且不是 Legacy 模式時生效。其他裝置不套用。
- 僅在三指準備期間及成功起拖後 250ms 內，根據有效 HID 掃描間隔、
  前兩筆同方向速度、三根手指 X 軸的 8 倍數特徵及突然速度改變
  識別疑似爆發段。符合規則的 X 差值除以 8；不符合者完全保留。
- 不修改 Y 軸差值、Smooth 濾波器、Gain、正常位移、原始 HID 座標
  或持續拖曳。僅修改符合條件的輸出前 X 軸差值，不回補刪除位移。
- 判斷條件刻意保守，少見快速真實位移可能碰巧符合規則；
  亦無法保證尚未觀察到的異常都可偵測。若手感變差，關閉選項即可。
- 內建自我測試含正常、快速非量化、斜向、時序失效、左右爆發、
  缺少基線、控制器錨點及設定檔遷移等案例。
- 離線以相同校正規則重算既有 12 組手勢資料，29/29 筆已知異常
  通過偵測，其他有可比對差值的資料未被修改。這是 Python 等效
  規則驗證，不等於已在 Windows 編譯、實際執行或證實手感改善。

升級及 A/B 測試：
1. 完全退出舊版；另解壓縮新版 ZIP，雙擊 Build-EXE.cmd。
2. 成功後啟動 dist\ThreeFingerDrag.exe，視窗標題為 v0.4.4。
   保留既有 Speed、Threshold、Release、Smooth、Soft Start 等個人設定。
3. 尚未 Enable drag 時，於底部 Save report... / Show diagnostics
   旁確認 X-axis correction 勾選。若觸控板符合上方條件即允許調整。
4. 先啟用測試慢速/快速向左、向右、上下、中途停住繼續，
   並確認一般快速移動沒有變遲鈍。每次抬起三指間隔一秒。
5. X-fix 數字代表本次啟用期間已校正的 frame 數。
   暫時 Disable drag 後取消 X-axis correction，再啟用做對照，
   其他設定完全相同。本選項會儲存。
6. 如需回報：停止拖曳後勾選 Trace start (test)，保持 X-axis
   correction 開啟，Enable drag，再測 5~8 次（特別是快速左右）。
   直接按 Save report... 匯出 ThreeFingerDrag-v043-report.txt。
   存檔前請勿再次 Enable drag（會清掉前一輪診斷與計數）。
   Trace start 預設關閉，只在測試時使用，會額外讀取游標位置。
   報告有 xfix=applied/pass、raw_scaled、corrected、filter_in、out，
   以及校正 frame 及 burst 統計。診斷資料不會自動寫入或上傳。
7. 若新版使用滿意，可備份舊 EXE、完全退出後覆蓋原固定路徑。
   若不滿意，可關閉 X-axis correction 或直接使用原版。

本包為 Windows 原始碼與一次性 EXE 建置器，沒有預先編譯 EXE。
目前環境沒有 Windows C# 編譯器，已檢查來源、封裝及等效規則，
Windows 編譯、自我測試及觸控板手感仍需實際驗證。

以下保留 v0.4.1 原有設定與功能的說明（適用 v0.4.4）：

依你的實測手感排序 Smooth > Direct > Balanced，本版採用
Smooth 為首次啟動與 Restore defaults 的預設模式。
本版保留 Smooth 原有的持續拖曳濾波，並加入：
- Soft Start（預設開啟）：起拖門檻不再一次全部轉成滑鼠位移；
  第一筆傳入濾波器的位移上限為 4 個像素，接下來約 28ms
  平順恢復正常速度。吃掉的初始位移不會在後面補發。
  拖曳中途停住再移動、或釋放寬限期內續拖，不會重新觸發起步。
  Direct / Balanced 也可用；Legacy 不套用。
- Uncoalesced moves 預設關閉，讓 Windows 合併滑鼠移動訊息，
  以改善調整視窗大小的體感。保留手動開啟選項。
- 單次滑鼠注入失敗或 HID 不完整時，先取消該次手勢並安全釋放；
  確認釋放成功且收到完整的全手指離開畫面後，才接受下一次手勢。
  如果放開滑鼠失敗，仍停用並重試放開，不會自動重新啟用。
- 視窗標題顯示 Administrator 或 Standard；系統匣提供
  Restart as administrator...（需同帳號並確認 Windows UAC）。
- 診斷報告新增程序 CPU 平均/峰值：僅最新啟用期間內有移動
  注入的約一秒採樣區間，依邏輯處理器總數正規化。
  此值不是整台電腦的 CPU，也不包含 DWM 或被拖動的應用程式。
  採樣區間不足時顯示 N/A。

第一次啟動（在 Windows 10/11）
------------------------------
1. 完全結束舊版 ThreeFinger Drag 及 FastGestures。
2. 保留 Windows 觸控板三指滑動及點選都設為「無」。
3. 將整個 ZIP 解壓縮到固定資料夾（例如 D:\Tools\ThreeFingerDrag）。
4. 雙擊 Run-ThreeFingerDrag.cmd。
   首次會自動使用 Windows .NET Framework 內建的 csc.exe，
   編譯成 dist\ThreeFingerDrag.exe，並執行狀態機/濾波/設定檔自我測試。
   測試成功後才啟動 EXE。不需另裝 Visual Studio 或 .NET SDK。
5. 以後直接雙擊 dist\ThreeFingerDrag.exe 即可，
   不再需要 PowerShell、CMD、原始碼或再次編譯。EXE 仍使用
   Windows 內建的 .NET Framework（非跨平台自包含檔案）。
6. 確認 Motion mode = Smooth、Soft Start 已勾選、
   Uncoalesced moves 未勾選，勾選 Enable drag，開始使用。
   如果你已調整過本版設定，之後會使用你的上次設定，而不是每次
   強制改回 Smooth。v0.4 的已儲存選項（包含 Uncoalesced）
   原樣保留；新欄位 Soft Start 預設開啟。還原預設才套用全部新預設。

從舊版升級：先在新資料夾執行 Build-EXE.cmd，確認成功後，
從舊版系統匣 Exit，備份原 EXE，將新版 dist\ThreeFingerDrag.exe
複製到原本 EXE 路徑覆蓋。維持原啟動路徑及個人設定。
也可保留兩個 EXE 以便比較，但請勿同時執行。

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
Uncoalesced moves 預設關閉；Soft Start、Lightweight diagnostics、X-axis correction 預設啟用（校正僅限符合的裝置）。
更改動作參數前請先停用拖曳；更改後設定自動儲存。
Show diagnostics：顯示先前的座標、觸控數、HID 封包等偵測介面。
Save report...：先停止拖曳，再儲存 TXT 診斷報告。
Restore defaults：停止拖曳並重設動作設定為 Smooth/55/110/18，
                   關閉 Start enabled 與 Uncoalesced moves，恢復 Soft Start、
                   Lightweight diagnostics 與 Close/minimize to tray；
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
  獨立顯示配置變動、無法釋放按鍵等安全停止後不會自動重啟拖曳；睡眠與鎖定依新版 Auto-resume 規則恢復。
正常關閉不會新增或更改登入的啟動設定。
想取消自動啟動：取消 Run at sign-in，或者雙擊 Remove-Startup.cmd
並按 Y，只移除 ThreeFingerDrag 的啟動登錄值。

設定儲存
--------
%LOCALAPPDATA%\ThreeFingerDrag\settings.xml
儲存模式、速度、釋放延遲、門檻、診斷選項、關閉至系統匣、
Start enabled、Soft Start、X-axis correction、Auto-resume。開機登入選項以實際登錄值為準。
設定檔只存在本機，程式不連網、不自動上傳診斷資料。
若設定損毀，會回到安全預設（Smooth、拖曳預設停用）。

建議驗收
--------
A. 在記事本等非重要視窗，快速向左/右三指拖曳、慢速拖曳、
   上下拖曳，再中途停住繼續。比較 Soft Start 開與關
   （切換前先 Disable drag），其他設定完全相同。
   起步位移有刻意少量減少，請確認沒有感覺明顯延遲。
   取消 Uncoalesced moves，測試連續改變視窗大小。
   拖曳至少 30 秒再 Save report，檢查 Process CPU 數字。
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
SendInput 受 Windows 權限限制，普通權限無法保證控制管理員視窗。
可由系統匣手動要求提升權限，或從檔案右鍵以系統管理員身分執行。
登入自動啟動不要求提升權限；不繞過 UAC，也不保證控制安全桌面。
清理工具若停止整個程序，留在系統匣的圖示可能只是未更新的殘影；
程式無法在自己被終止後自我重啟。本版不新增服務或守護程序。
若確定清理工具終止本程式，可在該工具自身設定加入例外（若支援），
或手動重開 EXE。如果只是輸入註冊失效，可試 Rescan 再 Enable。
強制終止程式、系統凍結或 UAC 等情境無法保證釋放模擬按鍵。
若異常先 Ctrl+Alt+F10，回到一般桌面，必要時實際按一次滑鼠主鍵。
已做來源結構檢查、封裝檢查及建置腳本/內建測試準備；
本次無 Windows 編譯器及實體觸控板，尚未實際編譯或驗證
新版手感、CPU、UAC 提權、系統匣及真實硬體上的恢復情況。
