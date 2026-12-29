using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Win32;
using System.Windows.Forms;

namespace TouchpadMonitor {
    public sealed class AppSettings {
        public string Mode="Smooth";
        public int Speed=55;
        public const int MaxReleaseMs=1000;
        public int Release=110;
        public int Threshold=18;
        public bool Lightweight=true;
        public bool Uncoalesced=false;
        public bool SoftStart=true;
        public bool XCorrection=true;
        public bool CloseToTray=true;
        public bool AutoEnable=false;
        public bool AutoResume=true;

        public void Validate() {
            MotionMode m;
            if(!Enum.TryParse<MotionMode>(Mode,false,out m) || !Enum.IsDefined(typeof(MotionMode),m)) Mode="Smooth";
            else Mode=m.ToString();
            Speed=Math.Max(10,Math.Min(200,Speed));
            Release=Math.Max(0,Math.Min(MaxReleaseMs,Release));
            Threshold=Math.Max(5,Math.Min(100,Threshold));
        }
    }

    internal static class SettingsStore {
        internal static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ThreeFingerDrag","settings.xml");
        private static readonly XmlSerializer Serializer=new XmlSerializer(typeof(AppSettings));

        internal static AppSettings Load(string path,out string warning) {
            warning="";
            try {
                if(!File.Exists(path)) return new AppSettings();
                using(var reader=XmlReader.Create(path,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536})) {
                    var v=(AppSettings)Serializer.Deserialize(reader);
                    if(v==null) throw new InvalidDataException("Settings file is empty.");
                    v.Validate(); return v;
                }
            } catch(Exception ex) { warning="Settings unreadable; using safe defaults. "+ex.Message; return new AppSettings(); }
        }
        internal static void Save(string path,AppSettings settings) {
            settings.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var writer=XmlWriter.Create(tmp,new XmlWriterSettings{Encoding=new UTF8Encoding(false),Indent=true})) Serializer.Serialize(writer,settings);
                if(File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            } finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
        internal static string SelfTest() {
            string dir=Path.Combine(Path.GetTempPath(),"ThreeFingerDrag-test-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"settings.xml"), warning;
            try {
                var defaults=Load(path,out warning);
                if(defaults.Mode!="Smooth" || defaults.AutoEnable || !defaults.CloseToTray || defaults.Uncoalesced || !defaults.SoftStart || !defaults.XCorrection || !defaults.AutoResume || warning!="")
                    throw new InvalidOperationException("Default settings failed");
                defaults.Speed=81; defaults.Release=70; defaults.Mode="Direct"; defaults.AutoEnable=true; defaults.CloseToTray=false; defaults.SoftStart=false; defaults.Uncoalesced=true; defaults.XCorrection=false; defaults.AutoResume=false;
                Save(path,defaults);
                var saved=Load(path,out warning);
                if(saved.Mode!="Direct"||saved.Speed!=81||saved.Release!=70||!saved.AutoEnable||saved.CloseToTray||saved.SoftStart||!saved.Uncoalesced||saved.XCorrection||saved.AutoResume||warning!="")
                    throw new InvalidOperationException("Settings round-trip failed");
                saved.Speed=999; saved.Release=9999; saved.Mode="INVALID"; Save(path,saved);
                saved=Load(path,out warning);
                if(saved.Mode!="Smooth"||saved.Speed!=200||saved.Release!=AppSettings.MaxReleaseMs||warning!="") throw new InvalidOperationException("Settings validation failed");
                saved.Release=750; Save(path,saved); saved=Load(path,out warning);
                if(saved.Release!=750||warning!="") throw new InvalidOperationException("Extended release round-trip failed");
                saved.Release=-1; saved.Validate(); if(saved.Release!=0) throw new InvalidOperationException("Release lower bound failed");
                File.WriteAllText(path,"<AppSettings><Mode>Smooth</Mode><Threshold>10</Threshold><Uncoalesced>false</Uncoalesced></AppSettings>");
                saved=Load(path,out warning);
                if(!saved.SoftStart||!saved.XCorrection||!saved.AutoResume||saved.Uncoalesced||saved.Threshold!=10||warning!="")
                    throw new InvalidOperationException("v0.4 settings migration failed");
                File.WriteAllText(path,"not xml");
                saved=Load(path,out warning);
                if(saved.Mode!="Smooth"||saved.AutoEnable||warning=="") throw new InvalidOperationException("Corruption recovery failed");
                return "Settings self-tests passed";
            } finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
        }
    }

    internal static class StartupRegistration {
        private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName="ThreeFingerDrag";
        internal static string Command { get { return "\"" + Path.GetFullPath(Application.ExecutablePath) + "\" --tray"; } }
        internal static bool IsCurrent(out bool oldPath) {
            oldPath=false;
            using(var key=Registry.CurrentUser.OpenSubKey(RunKey,false)) {
                string value=key==null?null:key.GetValue(ValueName) as string;
                if(String.IsNullOrEmpty(value)) return false;
                bool match=String.Equals(value,Command,StringComparison.OrdinalIgnoreCase);
                oldPath=!match; return match;
            }
        }
        internal static void Set(bool enabled) {
            if(enabled && Command.Length>260) throw new InvalidOperationException("Executable path is too long for Windows Startup. Move it to a shorter folder.");
            if(enabled) {
                using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
                    if(key==null) throw new IOException("Could not open your Startup registry key.");
                    key.SetValue(ValueName,Command,RegistryValueKind.String);
                }
            } else {
                using(var key=Registry.CurrentUser.OpenSubKey(RunKey,true)) {
                    if(key!=null) key.DeleteValue(ValueName,false);
                }
            }
        }
    }
}
