using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace TouchpadMonitor {
    public static class Program {
        internal static uint ShowMessage;
        internal static bool IsElevated {
            get {
                try {
                    using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent())
                        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                } catch { return false; }
            }
        }
        [STAThread]
        public static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            try {
                if(args.Any(x=>x=="--self-test")) {
                    DragSelfTest.Run(true); ResumePolicy.SelfTest(); SettingsStore.SelfTest(); PerformanceProbe.SelfTest(); return 0;
                }
                DragSelfTest.Run(); ResumePolicy.SelfTest();
                using(var mutex=new System.Threading.Mutex(false,@"Local\ThreeFingerDrag-v02")) {
                    bool acquired=false;
                    try {
                        try { acquired=mutex.WaitOne(args.Any(x=>x=="--admin-restart")?15000:0); } catch(System.Threading.AbandonedMutexException) { acquired=true; }
                        ShowMessage=Native.RegisterWindowMessage("ThreeFingerDrag.ShowSettings.04");
                        if(!acquired) {
                            if(ShowMessage!=0) Native.PostMessage(new IntPtr(0xffff),ShowMessage,IntPtr.Zero,IntPtr.Zero);
                            // Older versions do not implement the show message.
                            return 0;
                        }
                        using(var form=new MonitorForm(args.Any(x=>x=="--tray"))) {
                            try { Application.Run(form); } finally { form.EmergencyCleanup(); }
                        }
                    } finally { if(acquired) mutex.ReleaseMutex(); }
                }
                return 0;
            } catch(Exception ex) {
                MessageBox.Show(ex.ToString(),"ThreeFinger Drag - error",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
        public static void Run() { Main(new string[0]); }
    }

    internal static class Native {
        internal const uint Error = 0xffffffff, Input = 0x10000003, Preparsed = 0x20000005, Info = 0x2000000b;
        internal const int Success = 0x00110000;
        [StructLayout(LayoutKind.Sequential)]
        internal struct RawRegistration { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct RawDevice { public IntPtr Handle; public uint Type; }
        [StructLayout(LayoutKind.Explicit, Size=32)]
        internal struct DeviceInfo {
            [FieldOffset(0)] public uint Size;
            [FieldOffset(4)] public uint Type;
            [FieldOffset(8)] public uint Vendor;
            [FieldOffset(12)] public uint Product;
            [FieldOffset(16)] public uint Version;
            [FieldOffset(20)] public ushort Page;
            [FieldOffset(22)] public ushort Usage;
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct RawHeader { public uint Type, Size; public IntPtr Device, WParam; }
        // Native HIDP_CAPS is 64 bytes; only the fields used here are declared.
        [StructLayout(LayoutKind.Explicit, Size=64)]
        internal struct Caps {
            [FieldOffset(0)] public ushort Usage;
            [FieldOffset(2)] public ushort Page;
            [FieldOffset(4)] public ushort InputLength;
            [FieldOffset(44)] public ushort LinkCount;
            [FieldOffset(46)] public ushort InputButtons;
            [FieldOffset(48)] public ushort InputValues;
        }
        // HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS both have 72-byte stride.
        [StructLayout(LayoutKind.Explicit, Size=72)]
        internal struct ValueCaps {
            [FieldOffset(0)] public ushort Page;
            [FieldOffset(2)] public byte ReportId;
            [FieldOffset(6)] public ushort Link;
            [FieldOffset(12)] public byte IsRange;
            [FieldOffset(18)] public ushort BitSize;
            [FieldOffset(20)] public ushort ReportCount;
            [FieldOffset(40)] public int LogicalMin;
            [FieldOffset(44)] public int LogicalMax;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            public bool Has(ushort page, ushort usage) {
                return Page == page && (IsRange == 0 ? UsageMin == usage : usage >= UsageMin && usage <= UsageMax);
            }
        }
        [StructLayout(LayoutKind.Explicit, Size=72)]
        internal struct ButtonCaps {
            [FieldOffset(0)] public ushort Page;
            [FieldOffset(2)] public byte ReportId;
            [FieldOffset(6)] public ushort Link;
            [FieldOffset(12)] public byte IsRange;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            public bool Has(ushort page, ushort usage) {
                return Page == page && (IsRange == 0 ? UsageMin == usage : usage >= UsageMin && usage <= UsageMax);
            }
        }
        [DllImport("user32.dll", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterRawInputDevices(RawRegistration[] devices, uint count, uint size);
        [DllImport("user32.dll", SetLastError=true)]
        internal static extern uint GetRawInputDeviceList([Out] RawDevice[] devices, ref uint count, uint size);
        [DllImport("user32.dll", SetLastError=true, EntryPoint="GetRawInputDeviceInfoW")]
        internal static extern uint GetInfo(IntPtr device, uint command, ref DeviceInfo result, ref uint size);
        [DllImport("user32.dll", SetLastError=true, EntryPoint="GetRawInputDeviceInfoW")]
        internal static extern uint GetInfoPtr(IntPtr device, uint command, IntPtr data, ref uint size);
        [DllImport("user32.dll", SetLastError=true)]
        internal static extern uint GetRawInputData(IntPtr raw, uint command, IntPtr data, ref uint size, uint headerSize);
        [DllImport("hid.dll")] internal static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("hid.dll")] internal static extern int HidP_GetValueCaps(int type, [Out] ValueCaps[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] internal static extern int HidP_GetButtonCaps(int type, [Out] ButtonCaps[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] internal static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr data, byte[] report, uint len);
        [DllImport("hid.dll")] internal static extern uint HidP_MaxUsageListLength(int type, ushort page, IntPtr data);
        [DllImport("hid.dll")] internal static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages, ref uint count, IntPtr data, byte[] report, uint len);
        [DllImport("user32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr hWnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr hWnd,int id);
        [DllImport("wtsapi32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WTSRegisterSessionNotification(IntPtr hwnd,uint flags);
        [DllImport("wtsapi32.dll",SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        internal static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr wParam,IntPtr lParam);
        [DllImport("user32.dll",SetLastError=true)]
        private static extern IntPtr OpenInputDesktop(uint flags,[MarshalAs(UnmanagedType.Bool)] bool inherit,uint access);
        [DllImport("user32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetUserObjectInformationW(IntPtr obj,int index,StringBuilder info,uint bytes,out uint needed);
        internal static bool IsNormalDesktop() {
            IntPtr desktop=OpenInputDesktop(0,false,0x0001);
            if(desktop==IntPtr.Zero) return false;
            try {
                var name=new StringBuilder(256); uint needed;
                return GetUserObjectInformationW(desktop,2,name,(uint)(name.Capacity*2),out needed)
                    && String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
            } finally { CloseDesktop(desktop); }
        }
        internal static string DevicePath(IntPtr device) {
            uint chars=0;
            if(GetInfoPtr(device,0x20000007,IntPtr.Zero,ref chars)==Error||chars==0||chars>32768) return "";
            IntPtr buffer=Marshal.AllocHGlobal(checked((int)(chars+1)*2));
            try {
                Marshal.WriteInt16(buffer,(int)chars*2,0);
                uint length=chars;
                if(GetInfoPtr(device,0x20000007,buffer,ref length)==Error||length>chars) return "";
                return (Marshal.PtrToStringUni(buffer,(int)length)??"").TrimEnd('\0');
            } finally { Marshal.FreeHGlobal(buffer); }
        }
        internal static string ErrorText() { return new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message; }
    }

    internal struct Contact {
        internal uint Id;
        internal uint? X, Y;
        internal bool? Tip, Confidence;
    }

    internal sealed class Pad : IDisposable {
        internal readonly IntPtr Handle;
        internal readonly string DevicePath;
        private readonly bool correctionDevice;
        internal bool SupportsXCorrection { get { return correctionDevice && Cap.InputLength==14 && Math.Abs(CoordinateScale-1.0)<0.000001 && ParseError==""; } }
        internal readonly string Name;
        internal Native.Caps Cap;
        internal Native.ValueCaps[] Values = new Native.ValueCaps[0];
        internal Native.ButtonCaps[] Buttons = new Native.ButtonCaps[0];
        internal string ParseError = "";
        internal long Reports, Frames, Incomplete;
        internal int Peak;
        internal uint? LastCount, LastScan;
        internal string LastHex = "", State = "Waiting for reports";
        internal DateTime LastReport = DateTime.MinValue;
        internal readonly List<Contact> Latest = new List<Contact>(8);
        internal bool Complete, HasParsedFrame;
        internal bool? PhysicalClick;
        internal double CoordinateScale;
        private readonly Dictionary<byte,ushort[]> contactLinks=new Dictionary<byte,ushort[]>();
        private readonly List<Contact> pending = new List<Contact>(8);
        private readonly List<Contact> reportContacts=new List<Contact>(8);
        private readonly HashSet<uint> activeIds=new HashSet<uint>();
        private static readonly ushort[] NoLinks=new ushort[0];
        private int expected;
        private uint? pendingScan;
        private IntPtr pp;
        private ushort[] usageBuffer = new ushort[0];

        internal Pad(IntPtr handle, Native.DeviceInfo info) {
            Handle = handle;
            DevicePath=Native.DevicePath(handle);
            correctionDevice=info.Vendor==0x04F3 && info.Product==0x31C0 && info.Version==2;
            Name = String.Format("Touchpad {0:X4}:{1:X4} / v{2} / #{3:X}", info.Vendor, info.Product, info.Version, handle.ToInt64());
            try {
                uint size=0;
                if (Native.GetInfoPtr(handle, Native.Preparsed, IntPtr.Zero, ref size)==Native.Error || size==0 || size>1024*1024)
                    throw new InvalidOperationException("Preparsed data unavailable: "+Native.ErrorText());
                pp=Marshal.AllocHGlobal((int)size);
                if (Native.GetInfoPtr(handle, Native.Preparsed, pp, ref size)==Native.Error)
                    throw new InvalidOperationException("Preparsed data read failed: "+Native.ErrorText());
                if (Native.HidP_GetCaps(pp, out Cap)!=Native.Success)
                    throw new InvalidOperationException("HidP_GetCaps failed");
                ushort n=Cap.InputValues;
                if(n>0) {
                    Values=new Native.ValueCaps[n];
                    if(Native.HidP_GetValueCaps(0, Values, ref n, pp)!=Native.Success) throw new InvalidOperationException("HidP_GetValueCaps failed");
                    Array.Resize(ref Values,n);
                    foreach(var c in Values) if(c.Has(1,0x30)&&c.LogicalMax>c.LogicalMin) { CoordinateScale=3880.0/((double)c.LogicalMax-c.LogicalMin); break; }
                    foreach(var g in Values.Where(c=>c.Has(0x0d,0x51)).GroupBy(c=>c.ReportId))
                        contactLinks[g.Key]=g.Select(c=>c.Link).Distinct().OrderBy(x=>x).ToArray();
                }
                n=Cap.InputButtons;
                if(n>0) {
                    Buttons=new Native.ButtonCaps[n];
                    if(Native.HidP_GetButtonCaps(0, Buttons, ref n, pp)!=Native.Success) throw new InvalidOperationException("HidP_GetButtonCaps failed");
                    Array.Resize(ref Buttons,n);
                }
                uint max=Math.Max(Native.HidP_MaxUsageListLength(0,0x0d,pp),Native.HidP_MaxUsageListLength(0,9,pp));
                usageBuffer=new ushort[(int)Math.Max(1u, Math.Min(max, 65536u))];
            } catch(Exception ex) { ParseError=ex.Message; Dispose(); }
        }
        private uint? Read(ushort page, ushort link, ushort usage, byte[] report) {
            bool found=false;
            foreach(var c in Values) if(c.ReportId==report[0] && c.Link==link && c.Has(page,usage)) { found=true; break; }
            if(!found) return null;
            uint v;
            return Native.HidP_GetUsageValue(0,page,link,usage,out v,pp,report,(uint)report.Length)==Native.Success ? (uint?)v : null;
        }
        private bool? Flag(ushort link, ushort usage, byte[] report) { return ButtonFlag(0x0d,link,usage,report); }
        private bool? ButtonFlag(ushort page,ushort link,ushort usage,byte[] report) {
            bool found=false;
            foreach(var c in Buttons) if(c.ReportId==report[0] && c.Link==link && c.Has(page,usage)) { found=true; break; }
            if(found) {
                uint n=(uint)usageBuffer.Length;
                if(Native.HidP_GetUsages(0,page,link,usageBuffer,ref n,pp,report,(uint)report.Length)!=Native.Success) return null;
                for(int i=0;i<(int)n;i++) if(usageBuffer[i]==usage) return true;
                return false;
            }
            uint? v=Read(page,link,usage,report);
            return v.HasValue ? (bool?)(v.Value!=0) : null;
        }
        private uint? Global(ushort usage, byte[] report) {
            foreach(var c in Values) {
                if(c.ReportId!=report[0] || !c.Has(0x0d,usage)) continue;
                uint? v=Read(0x0d,c.Link,usage,report);
                if(v.HasValue) return v;
            }
            return null;
        }
        internal void Process(byte[] report,bool captureHex=true) {
            Reports++;
            LastReport=DateTime.Now;
            if(captureHex) LastHex=BitConverter.ToString(report,0,Math.Min(256,report.Length))+(report.Length>256?" ...":"");
            if(pp==IntPtr.Zero || report.Length==0) { State="Raw reports only; HID parser unavailable"; return; }
            if(report.Length!=Cap.InputLength) { Complete=false; State="Unexpected report length; raw data only"; return; }
            uint? count=Global(0x54,report), scan=Global(0x56,report);
            LastCount=count; LastScan=scan;
            PhysicalClick=ButtonFlag(9,0,1,report);
            List<Contact> contacts=reportContacts; contacts.Clear();
            // Use descriptor link collections instead of hard-coded byte offsets.
            ushort[] links; if(!contactLinks.TryGetValue(report[0],out links)) links=NoLinks;
            foreach(ushort link in links) {
                uint? id=Read(0x0d,link,0x51,report);
                if(!id.HasValue) continue;
                contacts.Add(new Contact { Id=id.Value, X=Read(1,link,0x30,report), Y=Read(1,link,0x31,report),
                    Tip=Flag(link,0x42,report), Confidence=Flag(link,0x47,report) });
            }
            if(!count.HasValue) {
                // Some vendor-specific descriptors lack the standard frame count.
                Latest.Clear(); Latest.AddRange(contacts); Complete=false; HasParsedFrame=false;
                State="Partial report only: no Contact Count field"; return;
            }
            if(count.Value>0) {
                if(expected>0) Incomplete++;
                pending.Clear(); pendingScan=scan;
                if(count.Value>256) { expected=0; State="Unexpected Contact Count"; Complete=false; return; }
                expected=(int)count.Value;
            } else if(expected==0) {
                // Zero without an incomplete frame is an empty frame.
                Latest.Clear(); PublishLatest(); return;
            } else if(pendingScan.HasValue && scan.HasValue && pendingScan!=scan) {
                Incomplete++; expected=0; pending.Clear(); Complete=false;
                State="Incomplete hybrid frame; waiting for next frame"; return;
            }
            int remaining=expected-pending.Count;
            int take=Math.Min(contacts.Count,Math.Max(remaining,0));
            for(int i=0;i<take;i++) pending.Add(contacts[i]);
            if(pending.Count>=expected) {
                Latest.Clear(); Latest.AddRange(pending); PublishLatest(); pending.Clear(); expected=0;
            } else {
                Complete=false;
                State=String.Format("Collecting hybrid frame {0}/{1}",pending.Count,expected);
            }
        }
        private void PublishLatest() {
            Complete=true; HasParsedFrame=true; Frames++;
            int? active=ActiveCount();
            if(active.HasValue) Peak=Math.Max(Peak,active.Value);
            State=active.HasValue ? "Complete frame" : "Complete frame; Tip Switch missing";
        }
        internal int? ActiveCount() {
            if(!HasParsedFrame) return null;
            activeIds.Clear();
            foreach(var c in Latest) {
                if(!c.Tip.HasValue) return null;
                if(c.Tip==true) activeIds.Add(c.Id);
            }
            return activeIds.Count;
        }
        internal void ResetFrameAssembly() {
            expected=0; pending.Clear(); pendingScan=null;
            LastCount=LastScan=null; Latest.Clear(); HasParsedFrame=Complete=false; PhysicalClick=null;
            State="Waiting for a fresh frame";
        }
        internal void Reset() {
            Reports=Frames=Incomplete=0; Peak=0; expected=0; pending.Clear(); pendingScan=null;
            LastCount=LastScan=null; LastHex=""; LastReport=DateTime.MinValue;
            Latest.Clear(); HasParsedFrame=Complete=false; State="Waiting for reports";
        }
        public void Dispose() { if(pp!=IntPtr.Zero) { Marshal.FreeHGlobal(pp); pp=IntPtr.Zero; } }
    }

    internal sealed class MonitorForm : Form {
        private readonly Dictionary<IntPtr,Pad> pads=new Dictionary<IntPtr,Pad>();
        private readonly ComboBox selector=new ComboBox();
        private readonly Label status=new Label(), headline=new Label(), detail=new Label();
        private readonly DataGridView table=new DataGridView();
        private readonly TextBox raw=new TextBox();
        private readonly Timer timer=new Timer();
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private readonly DragController drag;
        private readonly NotifyIcon tray=new NotifyIcon();
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem toggleItem;
        private Icon ownedIcon;
        private readonly CheckBox startup=new CheckBox{Text="Run at sign-in",AutoSize=true};
        private readonly CheckBox autoEnable=new CheckBox{Text="Start enabled",AutoSize=true};
        private readonly CheckBox autoResume=new CheckBox{Text="Auto-resume after sleep/unlock",Checked=true,AutoSize=true,Padding=new Padding(0,4,0,0)};
        private readonly ResumePolicy resume=new ResumePolicy();
        private string resumeDevicePath="";
        private int resumeSuccesses;
        private readonly CheckBox closeToTray=new CheckBox{Text="Close/minimize to tray",Checked=true,AutoSize=true};
        private readonly Label settingsStatus=new Label{AutoSize=true,ForeColor=Color.FromArgb(85,95,105),Padding=new Padding(0,6,0,0)};
        private bool loadingSettings,updatingStartup,exiting,constructed,initialTray;
        private bool diagnosticsVisible=true;
        private TableLayoutPanel layoutRoot,diagnosticMetrics;
        private Button diagnosticsButton;
        private void ToggleDiagnostics(bool visible) {
            diagnosticsVisible=visible;
            if(layoutRoot==null || diagnosticsButton==null) return;
            layoutRoot.SuspendLayout();
            diagnosticMetrics.Visible=table.Visible=raw.Visible=visible;
            layoutRoot.RowStyles[3].SizeType=SizeType.Absolute; layoutRoot.RowStyles[3].Height=visible?86:0;
            layoutRoot.RowStyles[9].SizeType=visible?SizeType.Percent:SizeType.Absolute; layoutRoot.RowStyles[9].Height=visible?65:0;
            layoutRoot.RowStyles[10].SizeType=visible?SizeType.Percent:SizeType.Absolute; layoutRoot.RowStyles[10].Height=visible?35:0;
            diagnosticsButton.Text=visible?"Hide diagnostics":"Show diagnostics";
            layoutRoot.ResumeLayout(true);
            int workHeight=Screen.FromControl(this).WorkingArea.Height;
            ClientSize=new Size(ClientSize.Width,visible?Math.Max(420,Math.Min(770,workHeight-65)):440);
            if(visible) { displayedPad=null; displayedReports=-1; RefreshView(); }
        }
        private string savedMessage="";
        private bool CanEnable { get { return !resume.Blocked && registered && hotkeyRegistered && !drag.ButtonOwned && Selected!=null && Selected.CoordinateScale>0 && Selected.ParseError==""; } }

        private void LoadSettings() {
            loadingSettings=true;
            string warning;
            AppSettings a=SettingsStore.Load(SettingsStore.FilePath,out warning);
            MotionMode chosen;
            if(!Enum.TryParse<MotionMode>(a.Mode,out chosen)) chosen=MotionMode.Smooth;
            mode.SelectedIndex=(int)chosen; gain.Value=a.Speed; delay.Value=a.Release; threshold.Value=a.Threshold;
            quiet.Checked=a.Lightweight; noCoalesce.Checked=a.Uncoalesced; softStart.Checked=a.SoftStart; xCorrection.Checked=a.XCorrection; closeToTray.Checked=a.CloseToTray; autoEnable.Checked=a.AutoEnable; autoResume.Checked=a.AutoResume;
            savedMessage=warning==""?"Settings loaded.":warning;
            loadingSettings=false;
            ReadStartup();
        }
        private void PersistSettings() {
            if(loadingSettings) return;
            try {
                AppSettings a=new AppSettings{Mode=ChosenMode.ToString(),Speed=(int)gain.Value,Release=(int)delay.Value,Threshold=(int)threshold.Value,
                    Lightweight=quiet.Checked,Uncoalesced=noCoalesce.Checked,SoftStart=softStart.Checked,XCorrection=xCorrection.Checked,CloseToTray=closeToTray.Checked,AutoEnable=autoEnable.Checked,AutoResume=autoResume.Checked};
                SettingsStore.Save(SettingsStore.FilePath,a);
                savedMessage="Settings saved locally.";
            } catch(Exception ex) { savedMessage="Save failed: "+ex.Message; AddDragEvent(savedMessage); }
            settingsStatus.Text=savedMessage;
        }
        private void ReadStartup() {
            updatingStartup=true;
            try {
                bool oldPath;
                bool current=StartupRegistration.IsCurrent(out oldPath);
                startup.Checked=current||oldPath;
                startup.Text=oldPath?"Run at sign-in (old path)":"Run at sign-in";
                if(oldPath) savedMessage="Old startup path. Uncheck and recheck to update.";
            } catch(Exception ex) { startup.Enabled=false; savedMessage="Startup unavailable: "+ex.Message; AddDragEvent(savedMessage); }
            finally { updatingStartup=false; }
            settingsStatus.Text=savedMessage;
        }
        private void StartupChanged() {
            if(updatingStartup || loadingSettings) return;
            try {
                if(startup.Checked) {
                    if(MessageBox.Show(this,"Launch ThreeFinger Drag in the tray at your Windows sign-in?\r\nKeep the EXE in its current folder.\r\nThis does not enable dragging unless Start enabled is checked.",
                        "Run at sign-in",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) { ReadStartup(); return; }
                }
                StartupRegistration.Set(startup.Checked);
                savedMessage=startup.Checked?"Sign-in startup enabled.":"Sign-in startup removed.";
            } catch(Exception ex) { savedMessage="Startup change failed: "+ex.Message; MessageBox.Show(this,savedMessage,"Startup"); }
            ReadStartup();
        }
        private void RestoreDefaults() {
            StopDrag("Restore defaults.");
            loadingSettings=true;
            mode.SelectedIndex=(int)MotionMode.Smooth; gain.Value=55; delay.Value=110; threshold.Value=18;
            noCoalesce.Checked=false; softStart.Checked=xCorrection.Checked=quiet.Checked=closeToTray.Checked=true; autoEnable.Checked=false; autoResume.Checked=true;
            loadingSettings=false; PersistSettings(); SyncDragControls();
        }
        private void CreateTray() {
            try { ownedIcon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { ownedIcon=null; }
            if(ownedIcon==null) ownedIcon=(Icon)SystemIcons.Application.Clone();
            Icon=ownedIcon; tray.Icon=ownedIcon;
            trayMenu=new ContextMenuStrip();
            trayMenu.Items.Add("Open settings",null,delegate { ShowSettings(); });
            toggleItem=new ToolStripMenuItem("Enable drag");
            toggleItem.Click+=delegate {
                if(drag.Enabled||resume.Pending) StopDrag("Disabled from system tray.");
                else { ShowSettings(); RequestEnable(true); }
            };
            trayMenu.Items.Add(toggleItem);
            trayMenu.Items.Add("Stop (Ctrl+Alt+F10)",null,delegate { StopDrag("Stopped from system tray."); });
            if(!Program.IsElevated) trayMenu.Items.Add("Restart as administrator...",null,delegate { ShowSettings(); RestartElevated(); });
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Exit ThreeFinger Drag",null,delegate { ExitApp(); });
            tray.ContextMenuStrip=trayMenu;
            tray.DoubleClick+=delegate { ShowSettings(); };
            tray.Text="ThreeFinger Drag - Disabled";
            tray.Visible=true;
        }
        private void ShowSettings() {
            if(IsDisposed || exiting) return;
            Show(); WindowState=FormWindowState.Normal; Activate(); RefreshView(); SyncDragControls();
        }
        private void HideToTray() {
            if(!tray.Visible || enablePrompt || exiting) return;
            if(drag.ButtonOwned) StopDrag("Hide window while button held.");
            Hide(); // keep the HWND and Raw Input registration alive
            UpdateTimerCadence();
        }
        private void RestartElevated() {
            if(Program.IsElevated || exiting) return;
            if(MessageBox.Show(this,"Restart with administrator rights? Windows will show a UAC prompt. Use the same Windows account. Dragging will stop before restarting.",
                "Restart as administrator",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            StopDrag("Restart requested.");
            if(drag.ButtonOwned) { MessageBox.Show(this,"Mouse release is pending. Wait before restarting."); return; }
            try {
                var info=new ProcessStartInfo(Application.ExecutablePath,"--admin-restart") { UseShellExecute=true,Verb="runas",WorkingDirectory=Path.GetDirectoryName(Application.ExecutablePath) };
                using(var child=Process.Start(info)) {
                    if(child==null) throw new InvalidOperationException("Windows did not start a new process.");
                }
                ExitApp();
            } catch(Exception ex) { MessageBox.Show(this,"Restart not completed. Dragging remains disabled.\r\n"+ex.Message,"ThreeFinger Drag"); }
        }
        private void ExitApp() {
            exiting=true; Close();
            if(!IsDisposed && drag.ButtonOwned) { exiting=false; ShowSettings(); }
        }
        internal void EmergencyCleanup() {
            try { if(drag!=null && drag.ButtonOwned) drag.Disable("Process exit",Now); }
            finally { CleanupResources(); DisposeOwnedIcon(); }
        }
        private void RequestEnable(bool prompt,bool recovered=false) {
            if(drag.Enabled) return;
            if(!recovered) CancelResume("Manual enable requested.");
            if(!CanEnable) {
                StopDrag("Device or emergency hotkey unavailable.");
                if(!Visible) tray.ShowBalloonTip(3500,"ThreeFinger Drag","Cannot enable yet. Open settings to check the touchpad.",ToolTipIcon.Warning);
                return;
            }
            if(prompt) {
                enablePrompt=true; promptCanceled=false;
                var result=MessageBox.Show(this,"Set Windows three-finger swipes and taps to Nothing first.\r\nCtrl+Alt+F10 stops dragging globally. Enable now?",
                    "Enable three-finger drag",MessageBoxButtons.YesNo,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2);
                enablePrompt=false;
                if(result!=DialogResult.Yes || promptCanceled || !CanEnable) { StopDrag("Enable canceled."); return; }
            }
            drag.Gain=(double)gain.Value/100.0; drag.DelayMs=(int)delay.Value; drag.Threshold=(double)threshold.Value;
            drag.Mode=ChosenMode; drag.SoftStart=softStart.Checked;
            drag.XCorrectionEnabled=xCorrection.Checked&&Selected!=null&&Selected.SupportsXCorrection&&drag.Mode!=MotionMode.Legacy; output.PixelMode=drag.Mode!=MotionMode.Legacy; output.NoCoalesce=drag.Mode!=MotionMode.Legacy&&noCoalesce.Checked;
            AddDragEvent("Mode="+drag.Mode+" gain="+drag.Gain+" soft-start="+drag.SoftStart+" x-correction="+drag.XCorrectionEnabled+" no-coalesce="+output.NoCoalesce+" lightweight="+quiet.Checked);
            drag.Trace.Enabled=traceStart.Checked; drag.Enable(Now,recovered); ResetCpuMeasurement(); SyncDragControls();
        }
        private readonly WindowsMouse output=new WindowsMouse();
        private readonly ComboBox mode=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=165 };
        private readonly CheckBox quiet=new CheckBox{Text="Lightweight diagnostics",Checked=true,AutoSize=true};
        private readonly CheckBox noCoalesce=new CheckBox{Text="Uncoalesced moves",Checked=false,AutoSize=true};
        private readonly CheckBox softStart=new CheckBox{Text="Soft Start",Checked=true,AutoSize=true};
        private readonly CheckBox xCorrection=new CheckBox{Text="X-axis correction",Checked=true,AutoSize=true,Padding=new Padding(4,5,0,0)};
        private readonly CheckBox traceStart=new CheckBox{Text="Trace start/resume (test)",Checked=false,AutoSize=true,Padding=new Padding(4,5,0,0)};
        private long cpuWall,cpuMoves;
        private double cpuLast,cpuActiveTotal,cpuActiveMax;
        private int cpuActiveSamples;
        private bool cpuAvailable;
        private double ProcessCpuMilliseconds() {
            using(var p=Process.GetCurrentProcess()) return p.TotalProcessorTime.TotalMilliseconds;
        }
        private void ResetCpuMeasurement() {
            cpuActiveTotal=cpuActiveMax=0; cpuActiveSamples=0; cpuWall=Now; cpuMoves=drag.Moves;
            try { cpuLast=ProcessCpuMilliseconds(); cpuAvailable=true; }
            catch { cpuAvailable=false; }
        }
        private void SampleCpu(long now) {
            if(!drag.Enabled || !cpuAvailable || now-cpuWall<1000) return;
            try {
                double current=ProcessCpuMilliseconds();
                double percent=Math.Max(0,(current-cpuLast)/(now-cpuWall)*100/Environment.ProcessorCount);
                if(drag.Moves!=cpuMoves) {
                    cpuActiveTotal+=percent; cpuActiveMax=Math.Max(cpuActiveMax,percent); cpuActiveSamples++;
                }
                cpuWall=now; cpuMoves=drag.Moves; cpuLast=current;
            } catch { cpuAvailable=false; }
        }
        private string CpuSummary {
            get { return cpuActiveSamples==0?"N/A":String.Format("avg {0:F2}% | peak {1:F2}% | {2} intervals",cpuActiveTotal/cpuActiveSamples,cpuActiveMax,cpuActiveSamples); }
        }
        private IntPtr rawBuffer=IntPtr.Zero;
        private int rawCapacity;
        private byte[] packetBuffer=new byte[0];
        private static readonly uint RawHeaderSize=(uint)Marshal.SizeOf(typeof(Native.RawHeader));
        private readonly PerformanceProbe performance=new PerformanceProbe();
        private void UpdateTimerCadence() {
            if(!constructed||exiting||IsDisposed||resourcesCleaned) return;
            int target=PerformanceProbe.TimerCadence(drag.NeedsFastTick,resume.Pending,Visible);
            if(timer.Interval!=target) timer.Interval=target;
        }
        private readonly Label timingLabel=new Label{AutoSize=true,Padding=new Padding(6,6,0,0)};
        private long lastTimingView;
        private MotionMode ChosenMode { get { return (MotionMode)Math.Max(0,mode.SelectedIndex); } }
        private readonly Queue<string> dragEvents=new Queue<string>();
        private readonly CheckBox enable=new CheckBox{Text="Enable drag",AutoSize=true,Enabled=false};
        private readonly NumericUpDown gain=new NumericUpDown{Minimum=10,Maximum=200,Value=55,Width=62,Increment=5};
        private readonly NumericUpDown delay=new NumericUpDown{Minimum=0,Maximum=AppSettings.MaxReleaseMs,Value=110,Width=62,Increment=10};
        private readonly NumericUpDown threshold=new NumericUpDown{Minimum=5,Maximum=100,Value=18,Width=62};
        private readonly Label dragStatus=new Label{Dock=DockStyle.Fill};
        private bool hotkeyRegistered,sessionRegistered,updatingEnable,enablePrompt,promptCanceled;
        private long lastRefresh;
        private long Now { get { return clock.ElapsedMilliseconds; } }
        private void AddDragEvent(string line) {
            dragEvents.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff")+" "+line);
            while(dragEvents.Count>300) dragEvents.Dequeue();
        }
        private void CancelResume(string reason) {
            if(resume.Pending) AddDragEvent("Auto-resume canceled: "+reason);
            resume.Cancel(); resumeDevicePath="";
        }
        private void PauseForSystem(ResumeBlock block,string reason) {
            if(drag==null) return;
            bool wasEnabled=drag.Enabled;
            if(wasEnabled) resumeDevicePath=Selected==null?"":Selected.DevicePath;
            resume.Pause(block,wasEnabled,autoResume.Checked&&!exiting);
            if(enablePrompt) promptCanceled=true;
            drag.Disable(reason,Now);
            if(drag.ButtonOwned||String.IsNullOrEmpty(resumeDevicePath)) CancelResume("Release or device identity unavailable.");
            if(resume.Pending) AddDragEvent("Auto-resume waiting: "+block);
            SyncDragControls();
        }
        private void WakeFromSystem(ResumeBlock block,string reason) {
            resume.Wake(block,Now);
            if(resume.Pending) AddDragEvent("Auto-resume event: "+reason);
            SyncDragControls();
        }
        private void PollAutoResume(long now) {
            if(!constructed||exiting||!resume.Pending||resume.Blocked) return;
            if(!autoResume.Checked||drag.ButtonOwned) { StopDrag("Auto-resume canceled for safety."); return; }
            if(resume.Expired(now)) { StopDrag("Auto-resume timed out; enable manually."); return; }
            if(!resume.Due(now)) return;
            resume.Retry(now);
            if(!Native.IsNormalDesktop()) return;
            if(!sessionRegistered) sessionRegistered=Native.WTSRegisterSessionNotification(Handle,0);
            if(!sessionRegistered) return;
            if(!hotkeyRegistered) hotkeyRegistered=Native.RegisterHotKey(Handle,0x5446,0x0002|0x0001|0x4000,0x79);
            Register();
            if(!registered||!hotkeyRegistered||!Scan()) return;
            // Reconnection may create a new handle. Never silently switch pads.
            var matches=pads.Values.Where(p=>String.Equals(p.DevicePath,resumeDevicePath,StringComparison.OrdinalIgnoreCase)
                &&String.Equals(Native.DevicePath(p.Handle),resumeDevicePath,StringComparison.OrdinalIgnoreCase)).ToList();
            if(matches.Count!=1||matches[0].ParseError!=""||matches[0].CoordinateScale<=0) return;
            for(int i=0;i<selector.Items.Count;i++) {
                if(((PadItem)selector.Items[i]).Pad==matches[0]) { selector.SelectedIndex=i; break; }
            }
            if(!CanEnable||!resume.Pending||!Native.IsNormalDesktop()) return;
            matches[0].ResetFrameAssembly();
            resume.Cancel(); resumeDevicePath="";
            RequestEnable(false,true);
            if(drag.Enabled) {
                resumeSuccesses++;
                AddDragEvent("Auto-resume restored; waiting for a fresh all-up HID frame.");
            }
            SyncDragControls();
        }
        private void StopDrag(string reason) {
            if(drag==null) return;
            CancelResume(reason);
            if(enablePrompt) promptCanceled=true;
            drag.Disable(reason,Now);
            SyncDragControls();
        }
        private void SyncDragControls() {
            UpdateTimerCadence();
            updatingEnable=true; enable.Checked=drag.Enabled; updatingEnable=false;
            enable.Enabled=CanEnable;
            // Always permit turning an enabled gesture off.
            if(drag.Enabled) enable.Enabled=true;
            gain.Enabled=delay.Enabled=threshold.Enabled=mode.Enabled=quiet.Enabled=noCoalesce.Enabled=softStart.Enabled=traceStart.Enabled=!drag.Enabled && !drag.ButtonOwned;
            xCorrection.Enabled=!drag.Enabled&&!drag.ButtonOwned&&Selected!=null&&Selected.SupportsXCorrection&&ChosenMode!=MotionMode.Legacy;
            if(toggleItem!=null) {
                toggleItem.Text=resume.Pending?"Cancel auto-resume":drag.Enabled?"Disable drag":"Enable drag";
                toggleItem.Checked=drag.Enabled; toggleItem.Enabled=resume.Pending||drag.Enabled||CanEnable;
                string text=resume.Pending?"ThreeFinger Drag - Auto-resume pending":drag.Enabled?"ThreeFinger Drag - "+drag.Mode+" (on)":"ThreeFinger Drag - Disabled";
                if(tray.Text!=text) tray.Text=text;
            }
            dragStatus.ForeColor=drag.Enabled?Color.FromArgb(0,105,78):Color.FromArgb(115,61,25);
            dragStatus.Text=(resume.Pending?"Auto-resume pending | "+(resume.Blocked?"Waiting for wake/unlock":"Checking touchpad") : drag.State+" | "+drag.Note)+"\r\nMouse down: "+drag.Starts+"   up: "+drag.Ends+"   move: "+drag.Moves+"   errors: "+drag.Failures+"   X-fix: "+drag.XCorrection.CorrectedFrames+
                (drag.ButtonOwned?"   BUTTON HELD":"")+"   Emergency: Ctrl+Alt+F10"+(hotkeyRegistered?"":" (unavailable)");
        }
        private readonly Queue<string> samples=new Queue<string>();
        private readonly Queue<string> rawSamples=new Queue<string>();
        private bool registered;
        private string registrationMessage="Not registered", lastError="";
        private long total;
        private Pad displayedPad;
        private long displayedReports=-1;
        private Pad Selected { get { return selector.SelectedItem as PadItem == null ? null : ((PadItem)selector.SelectedItem).Pad; } }
        private sealed class PadItem {
            internal Pad Pad;
            public override string ToString() { return Pad.Name; }
        }
        internal MonitorForm(bool startInTray) {
            initialTray=startInTray;
            drag=new DragController(output,AddDragEvent);
            Text="ThreeFinger Drag | v0.4.8"+(Program.IsElevated?" (Administrator)":" (Standard)");
            ClientSize=new Size(950,440); MinimumSize=new Size(850,475);
            Font=new Font("Segoe UI",10); BackColor=Color.White;
            var root=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=12, Padding=new Padding(18) };
            layoutRoot=root;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,55));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,86));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,58));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,65));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,35));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,40));
            Controls.Add(root);
            var title=new Label { Text="ThreeFinger Drag", Font=new Font("Segoe UI",23,FontStyle.Bold), Dock=DockStyle.Fill, ForeColor=Color.FromArgb(24,44,69) };
            root.Controls.Add(title,0,0);
            var bar=new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false };
            selector.DropDownStyle=ComboBoxStyle.DropDownList; selector.Width=410;
            bar.Controls.Add(selector); bar.Controls.Add(MakeButton("Rescan",delegate { StopDrag("Rescan"); Register(); Scan(); SyncDragControls(); })); bar.Controls.Add(MakeButton("Reset",delegate { StopDrag("Reset"); total=0; samples.Clear(); rawSamples.Clear(); foreach(var p in pads.Values) p.Reset(); RefreshView(); }));
            root.Controls.Add(bar,0,1);
            status.Dock=DockStyle.Fill; status.ForeColor=Color.FromArgb(38,79,110); root.Controls.Add(status,0,2);
            var metrics=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2 };
            diagnosticMetrics=metrics;
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,240)); metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            headline.Dock=DockStyle.Fill; headline.Font=new Font("Segoe UI",22,FontStyle.Bold); headline.ForeColor=Color.FromArgb(0,94,145);
            detail.Dock=DockStyle.Fill; metrics.Controls.Add(headline,0,0); metrics.Controls.Add(detail,1,0); root.Controls.Add(metrics,0,3);
            table.Dock=DockStyle.Fill; table.ReadOnly=true; table.AllowUserToAddRows=false; table.AllowUserToDeleteRows=false; table.RowHeadersVisible=false;
            table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill; table.BackgroundColor=Color.White; table.BorderStyle=BorderStyle.FixedSingle;
            foreach(string name in new[]{"Contact ID","HID X","HID Y","Tip switch","Confidence"}) table.Columns.Add(name,name);
            var settings=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
            settings.Controls.Add(enable);
            settings.Controls.Add(new Label{Text="Speed %",AutoSize=true,Padding=new Padding(8,6,0,0)});
            settings.Controls.Add(gain);
            settings.Controls.Add(new Label{Text="Release ms",AutoSize=true,Padding=new Padding(8,6,0,0)});
            settings.Controls.Add(delay);
            settings.Controls.Add(new Label{Text="Threshold",AutoSize=true,Padding=new Padding(8,6,0,0)});
            settings.Controls.Add(threshold);
            settings.Controls.Add(softStart);
            settings.Controls.Add(MakeButton("STOP",delegate { StopDrag("Stopped manually."); }));
            root.Controls.Add(settings,0,4);
            var tuning=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false };
            tuning.Controls.Add(new Label{Text="Motion mode",AutoSize=true,Padding=new Padding(0,6,0,0)});
            mode.Items.AddRange(new object[]{"Balanced","Direct","Smooth","Legacy v0.2"});
            mode.SelectedIndex=(int)MotionMode.Smooth; tuning.Controls.Add(mode); tuning.Controls.Add(noCoalesce); tuning.Controls.Add(quiet); tuning.Controls.Add(timingLabel);
            root.Controls.Add(tuning,0,5);
            var desktopOptions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
            desktopOptions.Controls.Add(startup); desktopOptions.Controls.Add(autoEnable); desktopOptions.Controls.Add(closeToTray);
            desktopOptions.Controls.Add(MakeButton("Restore defaults",delegate { RestoreDefaults(); }));
            root.Controls.Add(desktopOptions,0,6);
            var resumeOptions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0)};
            resumeOptions.Controls.Add(autoResume); resumeOptions.Controls.Add(settingsStatus);
            root.Controls.Add(resumeOptions,0,7);
            root.Controls.Add(dragStatus,0,8);
            root.Controls.Add(table,0,9);
            raw.Dock=DockStyle.Fill; raw.Multiline=true; raw.ReadOnly=true; raw.ScrollBars=ScrollBars.Vertical; raw.Font=new Font("Consolas",9);
            root.Controls.Add(raw,0,10);
            var bottom=new FlowLayoutPanel { Dock=DockStyle.Fill, WrapContents=false };
            bottom.Controls.Add(MakeButton("Save report...",delegate { SaveReport(); }));
            diagnosticsButton=MakeButton("Show diagnostics",delegate { ToggleDiagnostics(!diagnosticsVisible); }); bottom.Controls.Add(diagnosticsButton); bottom.Controls.Add(xCorrection); bottom.Controls.Add(traceStart);
            root.Controls.Add(bottom,0,11);
            ToggleDiagnostics(false);
            LoadSettings();
            CreateTray();
            selector.SelectedIndexChanged+=delegate { if(!resume.Pending) StopDrag("Touchpad selection changed."); RefreshView(); };
            selector.SelectionChangeCommitted+=delegate { StopDrag("Touchpad selection changed manually."); };
            enable.CheckedChanged+=delegate {
                if(updatingEnable) return;
                if(!enable.Checked) StopDrag("Disabled manually.");
                else RequestEnable(true);
            };
            mode.SelectedIndexChanged+=delegate { PersistSettings(); SyncDragControls(); };
            gain.ValueChanged+=delegate { PersistSettings(); };
            delay.ValueChanged+=delegate { PersistSettings(); };
            threshold.ValueChanged+=delegate { PersistSettings(); };
            noCoalesce.CheckedChanged+=delegate { PersistSettings(); };
            softStart.CheckedChanged+=delegate { PersistSettings(); };
            xCorrection.CheckedChanged+=delegate { PersistSettings(); };
            quiet.CheckedChanged+=delegate { PersistSettings(); };
            closeToTray.CheckedChanged+=delegate { PersistSettings(); };
            autoEnable.CheckedChanged+=delegate {
                if(loadingSettings) return;
                if(autoEnable.Checked && MessageBox.Show(this,"Automatically enable three-finger drag on later launches, without asking again?\r\nKeep Windows three-finger gestures set to Nothing. Ctrl+Alt+F10 stops it.",
                    "Start enabled",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) {
                    loadingSettings=true; autoEnable.Checked=false; loadingSettings=false;
                }
                PersistSettings();
            };
            autoResume.CheckedChanged+=delegate {
                if(!autoResume.Checked) CancelResume("Auto-resume option off.");
                PersistSettings(); SyncDragControls();
            };
            startup.CheckedChanged+=delegate { StartupChanged(); };
            Resize+=delegate { if(constructed && WindowState==FormWindowState.Minimized && closeToTray.Checked) HideToTray(); };
            timer.Interval=25; timer.Tick+=delegate {
                drag.Tick(Now);
                long now=Now;
                try { PollAutoResume(now); }
                catch(Exception ex) { lastError="Auto-resume: "+ex.Message; StopDrag("Auto-resume failed; enable manually."); }
                SampleCpu(now);
                // Avoid process/GUI counter queries in a live gesture or auto-resume retry.
                if(!drag.NeedsFastTick&&!resume.Pending)
                    performance.SampleIfDue(now,total,drag.Moves,rawCapacity,packetBuffer.Length);
                UpdateTimerCadence();
                bool foreground=Visible && Form.ActiveForm==this && WindowState!=FormWindowState.Minimized;
                int refreshInterval=!Visible?1000:(drag.Enabled&&quiet.Checked?(foreground?200:1000):100);
                if(now-lastRefresh>=refreshInterval) {
                    lastRefresh=now;
                    // Skip table drawing while the gesture is operating in another app.
                    if(Visible && (foreground || !drag.Enabled || !quiet.Checked)) RefreshView();
                    SyncDragControls();
                }
                if(now-lastTimingView>=500 && foreground) {
                    lastTimingView=now; timingLabel.Text=drag.ScanSamples>0?String.Format("Scan {0:F1} ms",drag.AvgScan):"Scan --";
                }
            }; timer.Start();
            Shown+=delegate {
                hotkeyRegistered=Native.RegisterHotKey(Handle,0x5446,0x0002|0x0001|0x4000,0x79); // Ctrl+Alt+F10
                if(!hotkeyRegistered) AddDragEvent("Emergency hotkey registration failed: "+Native.ErrorText());
                sessionRegistered=Native.WTSRegisterSessionNotification(Handle,0);
                if(!sessionRegistered) AddDragEvent("Session notification registration failed: "+Native.ErrorText());
                Register(); Scan(); SyncDragControls();
                constructed=true;
                performance.SampleIfDue(Now,total,drag.Moves,rawCapacity,packetBuffer.Length);
                UpdateTimerCadence();
                if(autoEnable.Checked) RequestEnable(false);
                if(initialTray) {
                    HideToTray();
                    if(autoEnable.Checked&&!drag.Enabled) tray.ShowBalloonTip(3500,"ThreeFinger Drag","Started in tray, but drag could not be enabled. Open settings.",ToolTipIcon.Warning);
                }
            };
        }
        private Button MakeButton(string label, Action action) {
            var b=new Button { Text=label, AutoSize=true, Height=32, Padding=new Padding(5,0,5,0) };
            b.Click+=delegate { action(); }; return b;
        }
        private void Register() {
            var r=new Native.RawRegistration{Page=0x0d,Usage=0x05,Flags=0x00000100|0x00002000,Target=Handle}; // INPUTSINK | DEVNOTIFY
            registered=Native.RegisterRawInputDevices(new[]{r},1,(uint)Marshal.SizeOf(typeof(Native.RawRegistration)));
            registrationMessage=registered?"Raw Input registered (background enabled)":"Registration failed: "+Native.ErrorText();
        }
        private bool DeviceInfo(IntPtr h,out Native.DeviceInfo info) {
            uint size=(uint)Marshal.SizeOf(typeof(Native.DeviceInfo));
            info=new Native.DeviceInfo{Size=size};
            return Native.GetInfo(h,Native.Info,ref info,ref size)!=Native.Error && info.Type==2 && info.Page==0x0d && info.Usage==0x05;
        }
        private Pad EnsurePad(IntPtr h) {
            Pad p; if(pads.TryGetValue(h,out p)) return p;
            Native.DeviceInfo info; if(!DeviceInfo(h,out info)) return null;
            p=new Pad(h,info); pads.Add(h,p); selector.Items.Add(new PadItem{Pad=p}); if(selector.SelectedIndex<0) selector.SelectedIndex=0;
            return p;
        }
        private bool Scan() {
            uint n=0, stride=(uint)Marshal.SizeOf(typeof(Native.RawDevice));
            if(Native.GetRawInputDeviceList(null,ref n,stride)==Native.Error) { lastError="Device enumeration: "+Native.ErrorText(); RefreshView(); return false; }
            if(n>10000) { lastError="Unexpected device count"; return false; }
            if(n==0) { foreach(var h in pads.Keys.ToList()) RemovePad(h); RefreshView(); return true; }
            var list=new Native.RawDevice[n];
            uint got=Native.GetRawInputDeviceList(list,ref n,stride);
            if(got==Native.Error) { lastError="Device enumeration: "+Native.ErrorText(); RefreshView(); return false; }
            var present=new HashSet<IntPtr>();
            for(int i=0;i<(int)got;i++) if(list[i].Type==2) { var p=EnsurePad(list[i].Handle); if(p!=null) present.Add(p.Handle); }
            foreach(var h in pads.Keys.Where(h=>!present.Contains(h)).ToList()) RemovePad(h);
            RefreshView(); return true;
        }
        private void RemovePad(IntPtr h) {
            Pad p; if(!pads.TryGetValue(h,out p)) return;
            if(p==Selected&&!resume.Pending) StopDrag("Touchpad disconnected.");
            for(int i=selector.Items.Count-1;i>=0;i--) if(((PadItem)selector.Items[i]).Pad==p) selector.Items.RemoveAt(i);
            p.Dispose(); pads.Remove(h);
            if(selector.Items.Count>0 && selector.SelectedIndex<0) selector.SelectedIndex=0;
        }
        protected override void WndProc(ref Message m) {
            if(resourcesCleaned) { base.WndProc(ref m); return; }
            try {
                if(Program.ShowMessage!=0 && (uint)m.Msg==Program.ShowMessage && constructed) ShowSettings();
                else if(m.Msg==0x0312 && m.WParam.ToInt64()==0x5446) StopDrag("Emergency hotkey activated.");
                else if(m.Msg==0x02B1) {
                    long code=m.WParam.ToInt64();
                    if(code==7) PauseForSystem(ResumeBlock.Locked,"Windows session locked.");
                    else if(code==8) WakeFromSystem(ResumeBlock.Locked,"Windows session unlocked.");
                    else if(code==2||code==4) PauseForSystem(ResumeBlock.Disconnected,"Windows session disconnected.");
                    else if(code==1||code==3) WakeFromSystem(ResumeBlock.Disconnected,"Windows session connected.");
                    else if(code==6) { StopDrag("Windows logoff."); resume.Pause(ResumeBlock.Disconnected,false,false); SyncDragControls(); }
                }
                else if(m.Msg==0x007E) {
                    if(resume.Pending) resume.Defer(Now);
                    else StopDrag("Display configuration changed.");
                }
                else if(m.Msg==0x0218) {
                    long code=m.WParam.ToInt64();
                    if(code==4) PauseForSystem(ResumeBlock.Sleep,"Windows suspended.");
                    else if(code==18||code==7) WakeFromSystem(ResumeBlock.Sleep,"Windows resumed.");
                    else if(code==6) { StopDrag("Unexpected critical resume; enable manually."); resume.Wake(ResumeBlock.Sleep,Now); SyncDragControls(); }
                }
                else if(m.Msg==0x0011 || m.Msg==0x0016) StopDrag("Windows shutdown.");
                else if(m.Msg==0x00ff) {
                    long started=Stopwatch.GetTimestamp();
                    try { ReadRaw(m.LParam); }
                    finally {
                        performance.RecordRaw(Stopwatch.GetTimestamp()-started);
                        UpdateTimerCadence();
                    }
                }
                else if(m.Msg==0x00fe) {
                    if(m.WParam.ToInt64()==2) RemovePad(m.LParam);
                    else if(m.WParam.ToInt64()==1) EnsurePad(m.LParam);
                    if(resume.Pending) resume.Defer(Now);
                }
            } catch(Exception ex) { lastError=ex.GetType().Name+": "+ex.Message; StopDrag("Input processing error: "+ex.Message); }
            base.WndProc(ref m);
        }
        private void ReadRaw(IntPtr rawHandle) {
            uint size=0, hs=RawHeaderSize;
            if(Native.GetRawInputData(rawHandle,Native.Input,IntPtr.Zero,ref size,hs)==Native.Error || size<hs+8 || size>1024*1024) return;
            if(rawCapacity<(int)size) {
                IntPtr replacement=Marshal.AllocHGlobal((int)size);
                if(rawBuffer!=IntPtr.Zero) Marshal.FreeHGlobal(rawBuffer);
                rawBuffer=replacement; rawCapacity=(int)size;
            }
            IntPtr mem=rawBuffer;
            {
                uint got=Native.GetRawInputData(rawHandle,Native.Input,mem,ref size,hs);
                if(got==Native.Error || got<hs+8) return;
                var header=(Native.RawHeader)Marshal.PtrToStructure(mem,typeof(Native.RawHeader));
                if(header.Type!=2 || header.Device==IntPtr.Zero) return;
                Pad pad=EnsurePad(header.Device); if(pad==null) return;
                int reportSize=Marshal.ReadInt32(mem,(int)hs), count=Marshal.ReadInt32(mem,(int)hs+4);
                if(reportSize<=0 || count<=0 || (long)reportSize*count>(long)got-hs-8) return;
                if(packetBuffer.Length!=reportSize) packetBuffer=new byte[reportSize];
                byte[] packet=packetBuffer;
                for(int i=0;i<count;i++) {
                    Marshal.Copy(IntPtr.Add(mem,(int)hs+8+i*reportSize),packet,0,reportSize);
                    long previousFrames=pad.Frames, previousIncomplete=pad.Incomplete;
                    bool sampleRaw=!quiet.Checked || pad.Reports%8==0;
                    pad.Process(packet,sampleRaw); total++;
                    if(drag.Enabled && pad==Selected && pad.Incomplete!=previousIncomplete)
                        drag.CancelGesture("Incomplete HID frame: wait for lift.",Now);
                    if(drag.Enabled && pad==Selected && pad.PhysicalClick==true && drag.ButtonOwned)
                        StopDrag("Physical touchpad click during drag.");
                    if(sampleRaw) {
                        rawSamples.Enqueue(String.Format("{0:HH:mm:ss.fff} {1} count={2} scan={3} {4}",DateTime.Now,pad.Name,Show(pad.LastCount),Show(pad.LastScan),pad.LastHex));
                        while(rawSamples.Count>240) rawSamples.Dequeue();
                    }
                    // Small bounded diagnostic history, not persisted unless user saves.
                    if(pad.Frames>previousFrames && pad.Complete && pad.HasParsedFrame) {
                        if(pad==Selected) {
                            if(drag.Enabled && pad.PhysicalClick==true && (drag.ButtonOwned || pad.ActiveCount()==3))
                                StopDrag("Physical touchpad click during gesture.");
                            else drag.Frame(pad.Latest,pad.CoordinateScale,Now,pad.LastScan);
                        }
                        if(!quiet.Checked || pad.Frames%4==0) {
                        string line=String.Format("{0:HH:mm:ss.fff} {1} contacts={2} peak={3} [{4}]",DateTime.Now,pad.Name,Show(pad.ActiveCount()),pad.Peak,
                            String.Join("; ",pad.Latest.Select(c=>String.Format("id={0} x={1} y={2} tip={3}",c.Id,Show(c.X),Show(c.Y),FlagText(c.Tip))).ToArray()));
                        samples.Enqueue(line); while(samples.Count>240) samples.Dequeue();
                        }
                    }
                }
            }
        }
        private static string Show(object value) { return value==null?"N/A":value.ToString(); }
        private static string FlagText(bool? value) { return !value.HasValue?"N/A":(value.Value?"ON":"OFF"); }
        private void RefreshView() {
            if(IsDisposed) return;
            status.Text=registrationMessage+" | Detected pads: "+pads.Count+" | Total reports: "+total+(lastError==""?"":"\r\n"+lastError);
            if(!diagnosticsVisible) return;
            Pad p=Selected;
            if(p==null) { displayedPad=null; displayedReports=-1; headline.Text="-- fingers"; detail.Text="No HID touchpad found (0D:05).\r\nTry Rescan or check Windows touchpad settings."; raw.Text="Waiting for device."; table.Rows.Clear(); return; }
            bool stale=p.LastReport!=DateTime.MinValue && (DateTime.Now-p.LastReport).TotalMilliseconds>800;
            int? active=p.ActiveCount();
            headline.Text=active.HasValue && !stale ? active.Value+" fingers" : "-- fingers";
            detail.Text="Peak active: "+p.Peak+"    Reports: "+p.Reports+"    Frames: "+p.Frames+
                "\r\n"+(stale?"No recent reports (last frame retained)":p.State)+"\r\nContact Count field: "+Show(p.LastCount)+"   Scan Time: "+Show(p.LastScan)+"   Incomplete: "+p.Incomplete;
            if(p.ParseError!="") detail.Text+="\r\n"+p.ParseError;
            if(displayedPad!=p || displayedReports!=p.Reports) {
                if(table.Rows.Count!=p.Latest.Count) {
                    table.Rows.Clear();
                    foreach(var c in p.Latest) table.Rows.Add(c.Id,Show(c.X),Show(c.Y),FlagText(c.Tip),FlagText(c.Confidence));
                } else {
                    for(int i=0;i<p.Latest.Count;i++) {
                        var c=p.Latest[i]; table.Rows[i].SetValues(c.Id,Show(c.X),Show(c.Y),FlagText(c.Tip),FlagText(c.Confidence));
                    }
                }
                displayedPad=p; displayedReports=p.Reports;
            }
            string s="Latest captured HID report (hex)\r\n"+(p.LastHex==""?"Waiting for touchpad movement...":p.LastHex);
            if(raw.Text!=s) raw.Text=s;
        }
        private void SaveReport() {
            string resumeBeforeSave=resume.Pending+" | blocks="+resume.Blocks+" | state="+drag.State+" | note="+drag.Note;
            int timerBeforeSave=timer.Interval;
            StopDrag("Saving diagnostic report.");
            string perfBeforeSave=performance.Report(Now,total,drag.Moves,rawCapacity,packetBuffer.Length,timerBeforeSave);
            using(var dialog=new SaveFileDialog{Filter="Text report (*.txt)|*.txt",FileName="ThreeFingerDrag-v048-report.txt",OverwritePrompt=true}) {
                if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                var sb=new StringBuilder();
                sb.AppendLine("ThreeFinger Drag 0.4.8 diagnostic | "+DateTime.Now.ToString("s"));
                sb.AppendLine("Auto-resume: option="+autoResume.Checked+" | successful restores="+resumeSuccesses+" | session notifications="+sessionRegistered);
                sb.AppendLine("Before save: resume pending="+resumeBeforeSave);
                sb.AppendLine("Privilege: "+(Program.IsElevated?"Administrator":"Standard"));
                sb.AppendLine("Windows: "+Environment.OSVersion+" | 64-bit OS: "+Environment.Is64BitOperatingSystem);
                sb.AppendLine(registrationMessage+" | Detected pads: "+pads.Count+" | Total: "+total);
                sb.AppendLine("Last error: "+lastError);
                sb.AppendLine("Drag state="+drag.State+" starts="+drag.Starts+" ends="+drag.Ends+" moves="+drag.Moves+" failures="+drag.Failures+" recoverable cancellations="+drag.RecoveredGestures+" drag continuations="+drag.Resumes);
                sb.AppendLine("Settings: speed="+gain.Value+"% release="+delay.Value+"ms threshold="+threshold.Value+"; hotkey="+hotkeyRegistered);
                sb.AppendLine("Motion: "+drag.Mode+" absolute-pixel="+output.PixelMode+" uncoalesced="+output.NoCoalesce+" lightweight="+quiet.Checked+" soft-start="+drag.SoftStart);
                sb.AppendLine("Process CPU (intervals with injected moves, normalized over logical CPUs): "+CpuSummary);
                sb.AppendLine(perfBeforeSave);
                sb.AppendLine(String.Format("Last enable session timing: arrival samples={0} average={1:F2}ms max={2:F2}ms burst(<=1ms)={3} gaps(>25ms)={4}",drag.TimingSamples,drag.AvgArrival,drag.MaxArrival,drag.BurstFrames,drag.LongGaps));
                sb.AppendLine(String.Format("Scan timing: samples={0} avg={1:F2}ms (valid 1..30ms)",drag.ScanSamples,drag.AvgScan));
                sb.AppendLine("While lightweight mode is enabled: raw/frame diagnostic history sampled 1/8 and 1/4; motion processing still uses every complete frame.");
                sb.AppendLine("X-axis correction: active in last session="+drag.XCorrectionEnabled+" | corrected frames="+drag.XCorrection.CorrectedFrames+" | bursts="+drag.XCorrection.Bursts+" | mixed frames="+drag.XCorrection.MixedFrames+" | mixed corrected contacts="+drag.XCorrection.MixedContacts);
                sb.AppendLine("X-axis profile: selected device supported="+(Selected!=null&&Selected.SupportsXCorrection)+" (04F3:31C0 v2, 14-byte reports, scale=1; non-Legacy only)");
                sb.AppendLine("Onset/resume trace: "+(drag.Trace.Enabled?"enabled in last session":"disabled in last session")+" | captures="+drag.Trace.Count);
                sb.AppendLine("Trace t=0 is successful DOWN, RESUME, or delayed RESUME_MOTION; raw_scaled = per-frame normalized touch delta before threshold, corrected = normalized displacement after X correction, xfix = applied/pass/off, x_contacts = ID:raw X delta in mask bit order, xfix_mask = 1/2/4 corrected contact bits (7 for full/edge), xfix_kind = mixed/full_or_edge/none, filter_in = scaled displacement after gain/optional Soft Start, out = filtered pixel delta.");
                sb.AppendLine("Cursor before/after are physical screen coordinate snapshots; target is the last scheduled absolute position. SendInput may be queued; after is not an acknowledgement.");
                sb.AppendLine("Limits: last 12 combined event captures, 200 ms before and 250 ms after event/first resumed motion, max 256 rows each; complete selected-pad frames only. No background file logging.");
                foreach(string line in drag.Trace.Lines()) sb.AppendLine(line);
                sb.AppendLine("Recent gesture transitions:");
                foreach(string line in dragEvents) sb.AppendLine(line);
                foreach(var p in pads.Values) {
                    sb.AppendLine("\r\n"+p.Name+" | usage 0D:05");
                    sb.AppendLine("Reports="+p.Reports+" frames="+p.Frames+" incomplete="+p.Incomplete+" peak active="+p.Peak);
                    sb.AppendLine("Report length="+p.Cap.InputLength+" values="+p.Values.Length+" buttons="+p.Buttons.Length+" parser error="+p.ParseError);
                    sb.AppendLine("Last state: "+p.State+"; raw report="+p.LastHex);
                    foreach(var c in p.Values) sb.AppendLine(String.Format("VALUE page={0:X} link={1} report={2} usage={3:X}-{4:X} bits={5} count={6} range={7}..{8}",c.Page,c.Link,c.ReportId,c.UsageMin,c.IsRange==0?c.UsageMin:c.UsageMax,c.BitSize,c.ReportCount,c.LogicalMin,c.LogicalMax));
                    foreach(var c in p.Buttons) sb.AppendLine(String.Format("BUTTON page={0:X} link={1} report={2} usage={3:X}-{4:X}",c.Page,c.Link,c.ReportId,c.UsageMin,c.IsRange==0?c.UsageMin:c.UsageMax));
                }
                sb.AppendLine("\r\nRecent completed frame samples (max 240):");
                foreach(string line in samples) sb.AppendLine(line);
                sb.AppendLine("\r\nRecent raw HID reports (max 240, touchpad only):");
                foreach(string line in rawSamples) sb.AppendLine(line);
                try { File.WriteAllText(dialog.FileName,sb.ToString(),new UTF8Encoding(true)); MessageBox.Show(this,"Report saved.","ThreeFinger Drag"); }
                catch(Exception ex) { MessageBox.Show(this,ex.Message,"Could not save report"); }
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            if(e.CloseReason==CloseReason.UserClosing && !exiting && constructed && closeToTray.Checked && tray.Visible) {
                e.Cancel=true; HideToTray(); base.OnFormClosing(e); return;
            }
            StopDrag("Closing.");
            if(drag.ButtonOwned && e.CloseReason==CloseReason.UserClosing) {
                e.Cancel=true; exiting=false; ShowSettings();
                MessageBox.Show(this,"Mouse release failed. Return to a normal desktop window and press Ctrl+Alt+F10. Release will be retried; then close again.","Release pending");
            }
            base.OnFormClosing(e);
        }
        private bool resourcesCleaned;
        private static void TryCleanup(Action action) {
            try { action(); } catch(Exception ex) { Debug.WriteLine("Cleanup: "+ex.Message); }
        }
        // Normal close and Application.Run's finally both reach this method.
        // Cleanup is idempotent and one failing disposal does not stop the rest.
        private void CleanupResources() {
            if(resourcesCleaned) return;
            resourcesCleaned=true; exiting=true;
            TryCleanup(delegate { timer.Stop(); timer.Dispose(); });
            if(IsHandleCreated) {
                TryCleanup(delegate { if(hotkeyRegistered) Native.UnregisterHotKey(Handle,0x5446); });
                TryCleanup(delegate { if(sessionRegistered) Native.WTSUnRegisterSessionNotification(Handle); });
            }
            hotkeyRegistered=sessionRegistered=false;
            TryCleanup(delegate {
                if(registered) {
                    var r=new Native.RawRegistration { Page=0x0d,Usage=0x05,Flags=1,Target=IntPtr.Zero };
                    Native.RegisterRawInputDevices(new[]{r},1,(uint)Marshal.SizeOf(typeof(Native.RawRegistration)));
                }
            });
            registered=false;
            TryCleanup(delegate { tray.Visible=false; });
            TryCleanup(delegate { tray.Dispose(); });
            TryCleanup(delegate { if(trayMenu!=null) trayMenu.Dispose(); });
            foreach(var p in pads.Values) TryCleanup(p.Dispose);
            pads.Clear(); packetBuffer=new byte[0];
            TryCleanup(delegate { if(rawBuffer!=IntPtr.Zero) { Marshal.FreeHGlobal(rawBuffer); rawBuffer=IntPtr.Zero; rawCapacity=0; } });
        }
        private void DisposeOwnedIcon() {
            TryCleanup(delegate { if(ownedIcon!=null) { ownedIcon.Dispose(); ownedIcon=null; } });
        }
        protected override void OnFormClosed(FormClosedEventArgs e) {
            try { StopDrag("Closed."); }
            finally {
                CleanupResources();
                try { base.OnFormClosed(e); } finally { DisposeOwnedIcon(); }
            }
        }
    }
}
