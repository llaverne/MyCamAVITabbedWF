using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using System.Xml.XPath;
using AForge.Video;

namespace MyIPCamAVIControl
{
    public sealed class RtspCamera
    {
        public string Id = Guid.NewGuid().ToString("N"), Name = "", User = "", Password = "", Uri = "", Transport = "tcp";
        public override string ToString() { return Name; }
        internal string Address()
        {
            var u = new UriBuilder(Uri);
            if (u.Scheme != "rtsp" || !String.IsNullOrEmpty(u.UserName) || !String.IsNullOrEmpty(u.Password))
                throw new ArgumentException("Enter an rtsp:// URI without embedded credentials.");
            u.UserName = System.Uri.EscapeDataString(User);
            u.Password = System.Uri.EscapeDataString(Password);
            return u.Uri.AbsoluteUri;
        }
    }
    public static class RtspCatalog
    {
        public static readonly List<RtspCamera> Cameras = new List<RtspCamera>();
        public static event EventHandler Changed;
        public static void Notify() { if (Changed != null) Changed(null, EventArgs.Empty); }
        public static void Load(XPathNavigator root)
        {
            Cameras.Clear();
            var nodes = root.Select("/Tabs/IPCameras/Camera");
            while (nodes.MoveNext())
            {
                var n = nodes.Current;
                var c = new RtspCamera { Id = n.GetAttribute("id", ""), Name = n.GetAttribute("name", ""), User = n.GetAttribute("uid", ""), Uri = n.GetAttribute("uri", ""), Transport = n.GetAttribute("transport", "") == "udp" ? "udp" : "tcp" };
                string p = n.GetAttribute("password", "");
                try { if (p.Length > 0) c.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(p), null, DataProtectionScope.CurrentUser)); }
                catch (CryptographicException) { MessageBox.Show("Re-enter the password for " + c.Name + ": it cannot be decrypted by this Windows account."); }
                catch (FormatException) { MessageBox.Show("Invalid saved password for " + c.Name); }
                Cameras.Add(c);
            }
        }
        public static void Save(XmlWriter w)
        {
            w.WriteStartElement("IPCameras");
            foreach (var c in Cameras)
            {
                w.WriteStartElement("Camera");
                w.WriteAttributeString("id", c.Id); w.WriteAttributeString("name", c.Name); w.WriteAttributeString("uid", c.User);
                w.WriteAttributeString("uri", c.Uri); w.WriteAttributeString("transport", c.Transport);
                w.WriteAttributeString("password", Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(c.Password), null, DataProtectionScope.CurrentUser)));
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
    }
    internal sealed class RtspSource : IVideoSource
    {
        private readonly RtspCamera camera;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly object gate = new object();
        private Thread worker; private Process process; private int frames; private long bytes;
        public RtspSource(RtspCamera c) { camera = c; }
        public string Source { get { return camera.Name; } }
        public int FramesReceived { get { return Interlocked.Exchange(ref frames, 0); } }
        public long BytesReceived { get { return Interlocked.Exchange(ref bytes, 0); } }
        public bool IsRunning { get { return worker != null && worker.IsAlive; } }
        public event NewFrameEventHandler NewFrame;
        public event VideoSourceErrorEventHandler VideoSourceError;
        public event PlayingFinishedEventHandler PlayingFinished;
        internal event Action ConnectionLost;
        public void Start() { if (IsRunning) return; stop.Reset(); worker = new Thread(Run) { IsBackground = true }; worker.Start(); }
        public void SignalToStop() { stop.Set(); lock (gate) Kill(process); }
        public void WaitForStop() { if (worker != null && worker != Thread.CurrentThread) worker.Join(); }
        public void Stop() { SignalToStop(); WaitForStop(); }
        private static void Kill(Process p) { try { if (p != null && !p.HasExited) p.Kill(); } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {} }
        internal static bool IsInstalled()
        {
            if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"))) return true;
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                try { if (File.Exists(Path.Combine(dir.Trim('"'), "ffmpeg.exe"))) return true; } catch (ArgumentException) {}
            return false;
        }
        internal static Process Launch(RtspCamera c)
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
            if (!File.Exists(exe)) exe = "ffmpeg.exe";
            var p = new Process { StartInfo = new ProcessStartInfo(exe, "-nostdin -hide_banner -loglevel info -rtsp_transport " + c.Transport + " -i \"" + c.Address() + "\" -an -sn -dn -c:v bmp -pix_fmt bgr24 -f image2pipe pipe:1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
            p.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                {
                    string message = e.Data.Replace(
                        c.Address(), "[RTSP URI]");

                    Debug.WriteLine("[FFmpeg] " + message);
                }
            }; // Never log URLs containing credentials.
            try { p.Start(); p.BeginErrorReadLine(); return p; } catch { p.Dispose(); throw; }
        }
        private static void ReadExact(Stream s, byte[] b, int offset, int count)
        {
            while (count > 0)
            {
                int n = s.Read(b, offset, count);

                if (n == 0)
                {
                    throw new EndOfStreamException(
                        $"FFmpeg stream closed. " +
                        $"Bytes received: {offset}, " +
                        $"Bytes remaining: {count}");
                }

                offset += n;
                count -= n;
            }
        }
        private static Bitmap ReadFrame(Stream s, out int size)
        {
            byte[] h = new byte[14]; ReadExact(s,h,0,h.Length);
            size = BitConverter.ToInt32(h,2);
            if (h[0] != 66 || h[1] != 77 || size < 54 || size > 100000000) throw new InvalidDataException();
            byte[] b = new byte[size]; Buffer.BlockCopy(h,0,b,0,14); ReadExact(s,b,14,size-14);
            using (var m = new MemoryStream(b)) using (var image = new Bitmap(m)) return new Bitmap(image);
        }
        internal static bool Test(RtspCamera c)
        {
            using (var p = Launch(c))
            using (var timeout = new System.Threading.Timer(_ => Kill(p), null, 30000, Timeout.Infinite))
            { try { int size; using (var b = ReadFrame(p.StandardOutput.BaseStream,out size)) return true; } finally { Kill(p); } }
        }
        private void Run()
        {
            while (!stop.WaitOne(0))
            {
                Process p = null;
                try
                {
                    lock (gate) { if (stop.WaitOne(0)) break; process = p = Launch(camera); }
                    using (var watchdog = new System.Threading.Timer(_ => Kill(p), null, 12000, Timeout.Infinite))
                    {
                        while (!stop.WaitOne(0))
                        {
                            int size; using (var b = ReadFrame(p.StandardOutput.BaseStream,out size))
                            { watchdog.Change(12000, Timeout.Infinite); Interlocked.Increment(ref frames); Interlocked.Add(ref bytes,size); if (NewFrame != null) NewFrame(this,new NewFrameEventArgs(b)); }
                        }
                    }
                }
                catch (Exception) { if (!stop.WaitOne(0)) { if (ConnectionLost != null) ConnectionLost(); if (VideoSourceError != null) VideoSourceError(this,new VideoSourceErrorEventArgs("RTSP stream unavailable; retrying.")); } }
                finally { lock (gate) { Kill(p); process = null; if (p != null) p.Dispose(); } }
                if (stop.WaitOne(5000)) break;
            }
            if (PlayingFinished != null) PlayingFinished(this,ReasonToFinishPlaying.StoppedByUser);
        }
    }
    internal sealed class RtspDialog : Form
    {
        private readonly TextBox name = new TextBox(), uid = new TextBox(), password = new TextBox(), uri = new TextBox();
        private readonly ComboBox transport = new ComboBox();
        private readonly Button test = new Button(), ok = new Button();
        public RtspCamera Camera { get; private set; }
        public RtspDialog(RtspCamera existing)
        {
            Text = existing == null ? "Add IP Camera" : "Edit IP Camera"; ClientSize = new Size(460,230); FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; MaximizeBox = MinimizeBox = false;
            var fields = new Control[] { name,uid,password,uri,transport }; string[] labels = { "Camera name", "UID", "Password", "RTSP URI", "Transport" };
            for (int i=0;i<fields.Length;i++) { Controls.Add(new Label { Text=labels[i], Location=new Point(12,15+i*32), AutoSize=true }); fields[i].SetBounds(115,12+i*32,330,24); Controls.Add(fields[i]); }
            password.UseSystemPasswordChar=true; transport.DropDownStyle=ComboBoxStyle.DropDownList; transport.Items.AddRange(new object[]{"tcp","udp"}); transport.SelectedIndex=0;
            if(existing!=null) { name.Text=existing.Name; uid.Text=existing.User; password.Text=existing.Password; uri.Text=existing.Uri; transport.SelectedItem=existing.Transport; }
            test.Text="Test Connection"; test.SetBounds(12,185,120,28); ok.Text="OK"; ok.SetBounds(280,185,75,28); var cancel=new Button { Text="Cancel",DialogResult=DialogResult.Cancel }; cancel.SetBounds(365,185,80,28); Controls.AddRange(new Control[]{test,ok,cancel}); CancelButton=cancel;
            Func<RtspCamera> read=()=> { var c=new RtspCamera { Name=name.Text.Trim(),User=uid.Text,Password=password.Text,Uri=uri.Text.Trim(),Transport=(string)transport.SelectedItem }; if(existing!=null)c.Id=existing.Id; if(c.Name.Length==0 || RtspCatalog.Cameras.Exists(x=>x.Id!=c.Id && String.Equals(x.Name,c.Name,StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Enter a unique camera name."); c.Address(); return c; };
            ok.Click+=(s,e)=> { try { Camera=read(); DialogResult=DialogResult.OK; } catch(Exception ex) { MessageBox.Show(ex.Message); } };
            test.Click+=async (s,e)=> { try { var c=read(); test.Enabled=ok.Enabled=false; bool result=await Task.Run(()=>RtspSource.Test(c)); if(!IsDisposed)MessageBox.Show(result?"Connection successful.":"Connection failed."); }
                catch (Exception ex)
                {
                    Debug.WriteLine("[RTSP] " + ex.GetType().FullName);

                    if (!IsDisposed)
                        MessageBox.Show(
                            "Connection failed: " + ex.GetType().Name,
                            "RTSP Error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                }
                finally { if(!IsDisposed)test.Enabled=ok.Enabled=true; } };
        }
    }
}
