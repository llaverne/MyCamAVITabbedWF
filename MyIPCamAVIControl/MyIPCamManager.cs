using System;
using System.Threading;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Text;
using AForge.Video;
using AForge.Video.DirectShow;
using AviFile;
using System.Diagnostics;

namespace MyIPCamAVIControl
{

    public partial class MyIPCamManager : UserControl
    {
        // **** PUBLIC PROPERTIES HERE:   **************************************************

        /// Camera selection:
        [Category("Data")]
        [Description("Gets or sets: Current camera index. int")]
        private int selectedCamera = 0;
        public int SelectedCamera
        {
            get => cboCameras.SelectedIndex;
            set => selectedCamera = value;
        }

        /// Resolution selection:
        [Category("Data")]
        [Description("Gets or sets: Current resolution index. int")]
        private int snapshotResolution = 0;
        public int SnapshotResolution
        {
            get => cboVideoResolution.SelectedIndex;
            set => snapshotResolution = value;
        }

        /// Capture enabled:
        [Category("Data")]
        [Description("Gets or sets: Enable Autocapture. bool")]
        private bool enableAutoCapture = false;
        public bool EnableAutoCapture
        {
            get => chkEnableAutoCapture.Checked;
            set => chkEnableAutoCapture.Checked = value;
        }

        /// Date & Time overlay enabled:
        [Category("Data")]
        [Description("Gets or sets: Enable DateTime overlay. bool")]
        private bool _enableDateTime = true;
        public bool EnableDateTime
        {
            get => chkDateTime.Checked;
            set => _enableDateTime = value;
        }

        /// Period:
        [Category("Data")]
        [Description("Gets or sets: Snapshot Period. string")]
        private string _Period = "3";
        public string Period
        {
            get => txtPeriod.Text;
            set => _Period = value;
        }

        /// Period Multiplier:
        [Category("Data")]
        [Description("Gets or sets: Period Multiplier index. int")]
        private int _PeriodMultiplier = 1;
        public int PeriodMultiplier
        {
            get => cboPeriod.SelectedIndex;
            set => _PeriodMultiplier = value;
        }


        /// Snapshot Nameing prefix:
        [Category("Data")]
        [Description("Gets or sets: Snapshot name prefix. string")]
        private string _NamePrefix = "Camera 1";
        public string NamePrefix
        {
            get => txtNamePrefix.Text;
            set => _NamePrefix = value;
        }

        /// Add Snapshot Frame Count enabled:
        [Category("Data")]
        [Description("Gets or sets: Enable Snapshot Frame Count. bool")]
        private bool _AddFrameCount = true;
        public bool AddFrameCount
        {
            get => chkAddFrameCount.Checked;
            set => _AddFrameCount = value;
        }

        /// Add Snapshot Date/Time enabled:
        [Category("Data")]
        [Description("Gets or sets: Enable Snapshot Date/Time. bool")]
        private bool _addDateTime = true;
        public bool AddDateTime
        {
            get => chkAddDateTime.Checked;
            set => _addDateTime = value;
        }

        /// Snapshot Format:
        [Category("Data")]
        [Description("Gets or sets: Snapshot Format index. int")]
        private int _SnapshotFormat = 0;
        public int SnapshotFormat
        {
            get => _SnapshotFormat;
            set => _SnapshotFormat = value;
        }

        /// Snapshot Path:
        [Category("Data")]
        [Description("Gets or sets: Snapshot folder path. string")]
        private string _SnapshotPath = @"D:\Videos";
        public string SnapshotPath
        {
            get => lnkPath.Text;
            set => _SnapshotPath = value;
        }

        /// Frame count:
        [Category("Data")]
        [Description("Gets or sets: Snapshot Frame Count. int")]
        private int intFrameCount = 1;
        public int FrameCount
        {
            get => intFrameCount;
            set => intFrameCount = value;
        }

        /// Add data/text labels:
        [Category("Data")]
        [Description("Gets or sets: Data/Text label overlay. array")]
        private string[,] _aryLabels;
        // <Label Input="DateTime" Text="Time" Font="" FontSize="" FontColor="" HorizontalDivision="4" VerticalDivision="1" DisplayMode="" DisplayHighValue=""
        // DisplayLowValue="" DataHighAlertValue="" DataHighAlertFontSize="" DataHighAlertFontColor="" DataLowAlertValue="" DataLowAlertFontSize="" 
        // DataLowAlertFontColor="" Enabled="true" />
        public string[,] aryLabels
        {
            get => aryLabels;
            set => _aryLabels = value;
        }


        /// Invert image checkbox:
        [Category("Data")]
        [Description("Gets or sets: Invert Image. bool")]
        public bool InvertImage
        {
            get => chkInvertImage.Checked;
            set => chkInvertImage.Checked = value;
        }

        /// Check & Close camera connection:
        [Category("Action")]
        [Description("Gets or sets: Disconnect camera if connected. bool")]
        private bool disconnected = true;
        public bool Disconnected
        {
            get
            {
                if (AForgeVideoSourcePlayer.VideoSource == null)
                { return true; }
                else
                { return false; }
            }

            set
            {
                if (value == true)
                {
                    disconnected = true;
                    Disconnect();
                }
                else
                {
                    disconnected = false;
                }

            }
        }

        public MyIPCamManager()
        {
            InitializeComponent();
            var add = new Button { Text = "Add IP Camera", Location = new Point(15, 43), Size = new Size(183, 23) };
            groupBox2.Text = "Camera Options";
            btnConfig.Top = 68; cboVideoResolution.Top = 94; label7.Top = 97; chkInvertImage.Top = 119;
            btnStart.Top = btnStop.Top = 139; btnSave.Top = 169;
            groupBox2.Controls.Add(add); add.Click += (sender, args) => EditCamera(null);
            ipAddButton = add;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Edit IP Camera", null, (sender,args) => { if (Disconnected && SelectedIp != null) EditCamera(SelectedIp); });
            menu.Items.Add("Remove IP Camera", null, (sender,args) => { var c = SelectedIp; if (Disconnected && c != null && MessageBox.Show("Remove " + c.Name + "?", "IP Camera", MessageBoxButtons.YesNo) == DialogResult.Yes) { RtspCatalog.Cameras.Remove(c); RtspCatalog.Notify(); } });
            cboCameras.ContextMenuStrip = menu;
            Disposed += (sender,args) => { RtspCatalog.Changed -= CatalogChanged; menu.Dispose(); };
        }

        private Button ipAddButton;
        private RtspSource rtspSource;
        private string savedCameraId;
        private bool refreshing;
        private RtspCamera SelectedIp { get { return cboCameras.SelectedItem as RtspCamera; } }
        public string CameraId
        {
            get { if (SelectedIp != null) return "ip:" + SelectedIp.Id; int i = cboCameras.SelectedIndex; return videoDevices != null && i >= 0 && i < videoDevices.Count ? "usb:" + videoDevices[i].MonikerString : savedCameraId ?? ""; }
            set { savedCameraId = value; }
        }
        private void EditCamera(RtspCamera existing)
        {
            using (var dlg = new RtspDialog(existing)) if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                if (existing != null) RtspCatalog.Cameras.Remove(existing);
                RtspCatalog.Cameras.Add(dlg.Camera); RtspCatalog.Notify();
                if (Disconnected) cboCameras.SelectedItem = dlg.Camera;
            }
        }
        private void CatalogChanged(object sender, EventArgs e) { if (Disconnected && videoDevices != null) RefreshCameras(CameraId, -1); }
        private void RefreshCameras(string id, int fallback)
        {
            refreshing = true; cboCameras.Items.Clear();
            foreach (FilterInfo device in videoDevices) cboCameras.Items.Add(device.Name);
            foreach (var c in RtspCatalog.Cameras) cboCameras.Items.Add(c);
            int index = -1;
            for (int i=0;i<videoDevices.Count;i++) if (id == "usb:" + videoDevices[i].MonikerString) index=i;
            for (int i=0;i<RtspCatalog.Cameras.Count;i++) if (id == "ip:" + RtspCatalog.Cameras[i].Id) index=videoDevices.Count+i;
            if (index < 0 && String.IsNullOrEmpty(id) && fallback >= 0 && fallback < videoDevices.Count) index=fallback;
            cboCameras.SelectedIndex=index; refreshing=false; cboCameras_SelectedIndexChanged(this,EventArgs.Empty);
        }

        // *** Global Variables:  *********************************************************************************************************************

        // DATE/TIME FORMAT FOR CAPTURE FILES:
        private string strDateTimeFormat = "yy-MM-dd hh.mm.ss tt";

        // LAST FRAME OF VIDEO STREAM CONTAINER:
        private Bitmap btmNewFrame;

        // Previous Frame (used if no new frame at time of SAVE)
        private Bitmap btmPreviousFrame;

        // Protect access
        private readonly object frameLock = new object();

        // SELECTED IMAGE FORMAT FOR CAPTURE & AVI CREATION:
        private ImageFormat objFormat;

        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private VideoCapabilities[] videoCapabilities;
        private VideoCapabilities[] snapshotCapabilities;

        private void ManageCamera_Load(object sender, EventArgs e)
        {
            // SET DEFAULTS:
            txtResetFrameCounter.Text = intFrameCount.ToString();
            cboPeriod.SelectedIndex = _PeriodMultiplier;
            txtPeriod.Text = _Period;
            txtNamePrefix.Text = _NamePrefix;
            lnkPath.Text = _SnapshotPath;
            lblNextSnapshot.Text = "*** DISABLED *** )";
            chkDateTime.Checked = _enableDateTime;
            chkAddDateTime.Checked = _addDateTime;
            chkAddFrameCount.Checked = _AddFrameCount;
            cboFormat.SelectedIndex = _SnapshotFormat;
            chkInvertImage.Checked = InvertImage;

            // Create permanent objects:
            ToolTip1.SetToolTip(this.chkDateTime, "Show snaphot date & time on picture");
            ToolTip1.SetToolTip(this.btnMakeAVI, "Using " + cboFormat.Text + " files, located in " + lnkPath.Text);

            // Get the list of available USB cameras:
            videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice); // VideoInputDevice is the list of local cams only, generated by Windows.

            RtspCatalog.Changed += CatalogChanged;
            RefreshCameras(savedCameraId, selectedCamera);
            EnableConnectionControls(true);
            if (!disconnected && cboCameras.SelectedIndex >= 0) btnStart.PerformClick();
        }

        private void ManageCamera_ControlRemoved(object sender, FormClosingEventArgs e)
        {
            Disconnect();

            // Save settings:
            //settings.PutSetting("MainForm/Top", this.Top);
            //settings.PutSetting("MainForm/Left", this.Left);
        }

        // Enable/disable connection related controls:
        private void EnableConnectionControls(bool enable)
        {
            // Camera is NOT running so enable these:
            cboCameras.Enabled = enable;
            cboVideoResolution.Enabled = enable && SelectedIp == null && videoSource != null;
            ipAddButton.Enabled = enable;
            btnStart.Enabled = enable && cboCameras.SelectedIndex >= 0;
            //cboFormat.Enabled = enable;
            // ... however, disable these:
            btnStop.Enabled = !enable;
            btnSave.Enabled = !enable;
            btnConfig.Enabled = !enable && SelectedIp == null;

        }

        // New camera is selected
        private void cboCameras_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (refreshing || videoDevices == null) return;
            cboVideoResolution.Items.Clear();
            videoSource = null; videoCapabilities = null;
            cboVideoResolution.Enabled = false;
            btnStart.Enabled = cboCameras.SelectedIndex >= 0;
            if (cboCameras.SelectedIndex >= 0 && cboCameras.SelectedIndex < videoDevices.Count)
            {
                cboVideoResolution.Enabled = true;
                videoSource = new VideoCaptureDevice(videoDevices[cboCameras.SelectedIndex].MonikerString);
                EnumeratedSupportedFrameSizes(videoSource);
            }
        }

        // Get supported video sizes
        private void EnumeratedSupportedFrameSizes(VideoCaptureDevice videoDevice)
        {
            this.Cursor = Cursors.WaitCursor;

            try
            {
                videoCapabilities = videoDevice.VideoCapabilities;
                snapshotCapabilities = videoDevice.SnapshotCapabilities;

                foreach (VideoCapabilities capabilty in videoCapabilities)
                {
                    string item = string.Format(
                        "{0} x {1}", capabilty.FrameSize.Width, capabilty.FrameSize.Height);

                    if (!cboVideoResolution.Items.Contains(item))
                    {
                        cboVideoResolution.Items.Add(item);
                    }
                }
            }
            catch (Exception e) { myErrorHandler(this, e); }
            finally { this.Cursor = Cursors.Default; }

            if (cboVideoResolution.Items.Count > 0)
            {
                cboVideoResolution.Enabled = true;
                cboVideoResolution.SelectedIndex = Math.Max(0, Math.Min(snapshotResolution, cboVideoResolution.Items.Count - 1));
            }
            else
            {
                cboVideoResolution.Enabled = false;
            }
        }

        private void btnStart_Click(object sender, EventArgs e)
        {
            if (SelectedIp != null)
            {
                if (!RtspSource.IsInstalled()) { MessageBox.Show("Install FFmpeg or place ffmpeg.exe beside the application."); return; }
                rtspSource = new RtspSource(SelectedIp);
                rtspSource.NewFrame += videoDevice_NewFrame;
                rtspSource.ConnectionLost += ClearFrames;
                EnableConnectionControls(false);
                AForgeVideoSourcePlayer.VideoSource = rtspSource;
                AForgeVideoSourcePlayer.Start();
                return;
            }
            if (videoSource != null)
            {
                if ((videoCapabilities != null) && (videoCapabilities.Length != 0))
                {
                    videoSource.VideoResolution = videoCapabilities[cboVideoResolution.SelectedIndex];
                    videoSource.NewFrame += videoDevice_NewFrame;

                }

                EnableConnectionControls(false);

                AForgeVideoSourcePlayer.VideoSource = videoSource;
                AForgeVideoSourcePlayer.Start();

                if (enableAutoCapture)
                    chkEnableAutoCapture.Select();
            }

        }

        private void btnStop_Click(object sender, EventArgs e)
        {
            chkEnableAutoCapture.Enabled = false;
            Disconnect();
        }

        // Disconnect from video device
        public void Disconnect()
        {
            // Stop automatic snapshots first.
            chkEnableAutoCapture.Checked = false;

            if (AForgeVideoSourcePlayer.VideoSource != null)
            {
                // Stop receiving NewFrame events before shutting down.
                if (videoSource != null)
                {
                    videoSource.NewFrame -= videoDevice_NewFrame;
                }

                if (rtspSource != null) rtspSource.NewFrame -= videoDevice_NewFrame;
                // Stop the video source player.
                AForgeVideoSourcePlayer.SignalToStop();
                AForgeVideoSourcePlayer.WaitForStop();
                AForgeVideoSourcePlayer.VideoSource = null;
                rtspSource = null;
            }

            // Dispose frames owned by our application.
            lock (frameLock)
            {
                if (btmNewFrame != null)
                {
                    btmNewFrame.Dispose();
                    btmNewFrame = null;
                }

                if (btmPreviousFrame != null)
                {
                    btmPreviousFrame.Dispose();
                    btmPreviousFrame = null;
                }
            }

            if (videoDevices != null && !Disposing && !IsDisposed) RefreshCameras(CameraId, -1);
            if (!Disposing && !IsDisposed) EnableConnectionControls(true);
        }

        private void ClearFrames()
        {
            lock (frameLock) { if (btmNewFrame != null) btmNewFrame.Dispose(); if (btmPreviousFrame != null) btmPreviousFrame.Dispose(); btmNewFrame = btmPreviousFrame = null; }
        }

        // *** New snapshot frame is available ****************************************************************************
        private void videoDevice_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            //This event is fired on each new frame received from video source.
            //The event is fired right after receiving and BEFORE displaying, giving user a chance to perform some image processing on the new frame and/or update it.

            //Note:Users should not keep references of the passed to the event handler image.
            //If user needs to keep the image, it should be cloned, since the original image will be disposed by the control when it is required.

            // https://csharp.hotexamples.com/examples/AForge.Controls/VideoSourcePlayer/-/php-videosourceplayer-class-examples.html
            // Example 4 for URL

            // Invert image?
            if (chkInvertImage.Checked)
            {
                eventArgs.Frame.RotateFlip(RotateFlipType.Rotate180FlipNone);
            }

            Graphics objCurrentFrame = Graphics.FromImage(eventArgs.Frame);
            // Show date & time on image?
            if (chkDateTime.Checked)
            {
                int intFontSize = 12;
                int intOpacity = 200;
                Color objTextColor = Color.FromArgb(intOpacity, Color.Red);
                int intLabelPadding = 10;

                int X = intLabelPadding;
                int Y = eventArgs.Frame.Height - intFontSize - intLabelPadding;

                objCurrentFrame.SmoothingMode = SmoothingMode.AntiAlias;

                using (Font objFont =
                    new Font("Arial", intFontSize, FontStyle.Bold))
                using (SolidBrush objTextBrush =
                    new SolidBrush(objTextColor))
                {
                    objCurrentFrame.DrawString(
                    DateTime.Now.ToString(),
                    objFont,
                    objTextBrush,
                    new Point(X, Y));
                }
            }

            objCurrentFrame.Dispose();

            Bitmap newFrame = (Bitmap)eventArgs.Frame.Clone();

            lock (frameLock)
            {
                if (btmPreviousFrame != null)
                {
                    btmPreviousFrame.Dispose();
                }

                btmPreviousFrame = btmNewFrame;
                btmNewFrame = newFrame;
            }

            //Enable checkbox AFTER video starts to avoid capture exception:
            if (chkEnableAutoCapture.InvokeRequired)
            {
                if (!chkEnableAutoCapture.Enabled)
                {
                    MethodInvoker method = delegate
                    {
                        chkEnableAutoCapture.Enabled = true;
                    };

                    if (InvokeRequired)
                        BeginInvoke(method);
                    else
                        method.Invoke();

                }
            }

        }
        // ****************************************************************************************************************

        // *** Deal with new captures: ************************************************************************************
        private void timer1_Tick(object sender, EventArgs e)
        {
            // Create file path for snapshot:
            string strFile = lnkPath.Text + "\\" + txtNamePrefix.Text;

            // Reset timer:
            double dblNewPeriod = CalculatePeriod();
            timer1.Interval = Convert.ToInt32(dblNewPeriod);

            if (chkAddFrameCount.Checked)
            {

                if (intFrameCount < 10)
                { strFile = strFile + " 000" + intFrameCount; } // add leading '0' for frames 1-9 for sorting later
                else if (intFrameCount < 100)
                { strFile = strFile + " 00" + intFrameCount; }
                else if (intFrameCount < 1000)
                { strFile = strFile + " 0" + intFrameCount; }
                else
                { strFile = strFile + " " + intFrameCount; }
            }

            if (chkAddDateTime.Checked)
            {
                strFile = strFile + " " + DateTime.Now.ToString(strDateTimeFormat);
            }

            strFile = strFile + "." + objFormat.ToString();

            try
            {
                // Get a copy of last snapshot for manipulation & saving:
                Bitmap btmSnapShot = null;

                lock (frameLock)
                {
                    if (btmNewFrame != null)
                    {
                        btmSnapShot = (Bitmap)btmNewFrame.Clone();
                    }
                    else if (btmPreviousFrame != null)
                    {
                        btmSnapShot = (Bitmap)btmPreviousFrame.Clone();
                    }
                }

                if (btmSnapShot == null)
                {
                    return;
                }


                string strCaption = "";

                // check for & ignore dark frames:
                var colors = new List<Color>();
                for (int x = 0; x < btmSnapShot.Size.Width; x += 20)
                {
                    for (int y = 0; y < btmSnapShot.Size.Height; y += 20)
                    {
                        colors.Add(btmSnapShot.GetPixel(x, y));
                    }
                }

                float imageBrightness = colors.Average(color => color.GetBrightness());
                if (imageBrightness < .1)
                {
                    strCaption = "Too dark";
                    btmSnapShot.Dispose();
                }
                else // Image is bright enough to save:
                {
                    lock (this)
                    {
                        btmSnapShot.Save(strFile, objFormat);
                        btmSnapShot.Dispose();

                        // Update Next Snapshot label:
                        string strFrameCount = (intFrameCount + 1).ToString();

                        strCaption = Convert.ToString(DateTime.Now.AddMilliseconds(dblNewPeriod)) + ", Frame# " + strFrameCount + ")";

                        lblNextSnapshot.Text = strCaption;

                        txtResetFrameCounter.Text = strFrameCount;


                        // Increment snapshot counter:
                        intFrameCount++;
                    }
                }
            }
            catch (Exception ex)
            {
                // Rarely, very rarely, a frame is missed and causes an exception.
                // myErrorHandler(this, ex);

            }
        }

        private void btnSave_Click(object sender, EventArgs e)
        {

            // Get a copy of last snapshot for manipulation & saving:
            Bitmap btmThisFrame;
            lock (frameLock) { if (btmNewFrame == null) return; btmThisFrame = (Bitmap)btmNewFrame.Clone(); }

            using (SaveFileDialog saveFileBox = new SaveFileDialog())
            {
                saveFileBox.InitialDirectory = lnkPath.Text;
                saveFileBox.Filter = "Bitmap files (*.bmp)|*.bmp|Jpeg files (*.jpg)|*.jpg|png files (*.png)|*.png|gif files (*.gif)|*.gif|All files (*.*)|*.*";
                saveFileBox.FilterIndex = 2;

                saveFileBox.FileName = txtNamePrefix.Text + " " + DateTime.Now.ToString(strDateTimeFormat); // adds date & time to file name.
                ImageFormat format = ImageFormat.Jpeg;

                if (saveFileBox.ShowDialog() == DialogResult.OK)
                {
                    string ext = Path.GetExtension(saveFileBox.FileName).ToLower();
                    switch (ext)
                    {
                        case ".bmp":
                            format = ImageFormat.Bmp;
                            break;
                        case ".gif":
                            format = ImageFormat.Gif;
                            break;
                        case ".ico":
                            format = ImageFormat.Icon;
                            break;
                        case ".jpg":
                            format = ImageFormat.Jpeg;
                            break;
                        case ".jpeg":
                            format = ImageFormat.Jpeg;
                            break;
                        case ".png":
                            format = ImageFormat.Png;
                            break;
                        case ".wmf":
                            format = ImageFormat.Wmf;
                            break;
                    }

                    try
                    {
                        lock (this)
                        {
                            btmThisFrame.Save(saveFileBox.FileName, format);
                            btmThisFrame.Dispose();
                        }
                    }
                    catch (Exception ex)
                    {
                        btmThisFrame.Dispose();
                        myErrorHandler(this, ex);
                    }
                }
            }



        }
        // ****************************************************************************************************************


        private void btnConfig_Click(object sender, EventArgs e)
        {
            VideoCaptureDevice videoSource = (VideoCaptureDevice)
            this.AForgeVideoSourcePlayer.VideoSource;
            videoSource.DisplayPropertyPage(IntPtr.Zero);
        }

        private void btnChangePath_Click(object sender, EventArgs e)
        {
            // Show the FolderBrowserDialog.
            folderBrowserDialog1.SelectedPath = lnkPath.Text;
            DialogResult result = folderBrowserDialog1.ShowDialog();

            if (result == DialogResult.OK)
            {
                lnkPath.Text = folderBrowserDialog1.SelectedPath;
                _SnapshotPath = folderBrowserDialog1.SelectedPath;
                ToolTip1.SetToolTip(this.btnMakeAVI, "Using " + cboFormat.Text + " files, located in " + _SnapshotPath.ToString());
            }

        }

        private void lnkPath_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            System.Diagnostics.Process.Start("Explorer", "/select," + ((LinkLabel)sender).Text);
        }

        private void chkEnableAutoCapture_CheckedChanged(object sender, EventArgs e)
        {
            if (chkEnableAutoCapture.Checked)
            {
                timer1.Enabled = true;
                timer1.Interval = 500;
                txtResetFrameCounter.Enabled = false;
            }
            else
            {
                timer1.Enabled = false;
                lblNextSnapshot.Text = "*** DISABLED *** )";
                txtResetFrameCounter.Enabled = true;
            }
        }


        private double CalculatePeriod()
        {
            double dblNewPeriod = Convert.ToDouble(txtPeriod.Text);
            int intMultiplier = 1;
            string strSelected = "";

            Action action = () => strSelected = cboPeriod.Text;
            this.Invoke(action);

            switch (strSelected)
            {
                case "Second(s)":
                    intMultiplier = 1000;
                    break;
                case "Minute(s)":
                    intMultiplier = (1000 * 60);
                    break;
                case "Hour(s)":
                    intMultiplier = (1000 * 60) * 60;
                    break;
            }

            dblNewPeriod = (dblNewPeriod * intMultiplier);

            return dblNewPeriod;
        }

        private void txtPeriod_KeyUp(object sender, KeyEventArgs e)
        {
            if (txtPeriod.Text != "")
            {
                if (Convert.ToInt16(txtPeriod.Text) > 200)
                    txtPeriod.Text = "200";
            }
        }


        private volatile bool showPreviewGrid;

        private void chkShowGrid_CheckedChanged(object sender, EventArgs e)
        {
            showPreviewGrid = chkShowGrid.Checked;
        }

        private static void DrawGrid(Bitmap image)
        {
            const int gridColumns = 30;
            const float lineWidth = 1f;
            const int opacity = 75;

            Color lineColor = Color.FromArgb(opacity, Color.White);

            using (Graphics graphics = Graphics.FromImage(image))
            using (Pen pen = new Pen(lineColor, lineWidth))
            {
                float step = (float)image.Width / gridColumns;

                // Draw vertical lines
                for (int i = 1; i < gridColumns; i++)
                    graphics.DrawLine(pen, i * step, 0,
                        i * step, image.Height - 1);

                // Draw horizontal lines
                for (int i = 1; i * step < image.Height; i++)
                    graphics.DrawLine(pen, 0, i * step,
                        image.Width - 1, i * step);
            }
        }

        private void Preview_NewFrame(object sender, ref Bitmap image)
        {
            if (!showPreviewGrid) return;
            // The player owns this display frame; capture uses its separate clone.
            DrawGrid(image);
        }

        private static Bitmap LoadAviFrame(string path, bool showGrid)
        {
            Bitmap bitmap = (Bitmap)Image.FromFile(path);
            if (!showGrid) return bitmap;
            using (bitmap)
            {
                Bitmap frame = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb);
                using (Graphics graphics = Graphics.FromImage(frame))
                    graphics.DrawImageUnscaled(bitmap, 0, 0);
                DrawGrid(frame);
                return frame;
            }
        }

        private void btnMakeAVI_Click(object sender, EventArgs e)
        {
            btnMakeAVI.Enabled = false;
            btnMakeAVI.Text = "Building...";
            IPFrameRateForm dlg = new IPFrameRateForm();
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                // Make a list of images to include:
                string strExtension = objFormat.ToString();
                strExtension = "*." + strExtension;
                string[] strFiles = Directory.GetFiles(_SnapshotPath.ToString(), strExtension);
                btnMakeAVI.Text = "Sorting..";
                Application.DoEvents();
                Array.Sort(strFiles);

                Bitmap bitmap = LoadAviFrame(strFiles[0], dlg.ShowGrid);
                //Begin a new AVI file
                AviManager aviManager;
                aviManager = new AviManager(_SnapshotPath.ToString() + "\\" + txtNamePrefix.Text + " " + DateTime.Now.ToString(strDateTimeFormat) + ".avi", false);
                //add a new video stream and one frame to the new file to initialize it
                VideoStream aviStream;
                aviStream = aviManager.AddVideoStream(false, dlg.Rate, bitmap);
                bitmap.Dispose();

                int intVideoSize = 0; // to determine video size limit

                for (int i = 1; i < strFiles.Length; i++)
                {
                    intVideoSize = intVideoSize + aviStream.FrameSize; //5,760,000

                    if (intVideoSize < 2000000000) //2GB Avi file limit reached?
                    {
                        bitmap = LoadAviFrame(strFiles[i], dlg.ShowGrid);

                        btnMakeAVI.Text = "Adding: " + i;
                        aviStream.AddFrame(bitmap);
                        Application.DoEvents();
                        bitmap.Dispose();
                    }
                    else
                    {
                        intVideoSize = 0;
                        aviManager.Close();
                        aviManager = new AviManager(_SnapshotPath.ToString() + "\\" + txtNamePrefix.Text + " " + DateTime.Now.ToString(strDateTimeFormat) + ".avi", false);
                        bitmap = LoadAviFrame(strFiles[i], dlg.ShowGrid);
                        aviStream = aviManager.AddVideoStream(false, dlg.Rate, bitmap);
                        bitmap.Dispose();
                    }

                }

                if (aviManager != null)
                {
                    aviManager.Close();
                }

                btnMakeAVI.Text = "Make AVI";
                btnMakeAVI.Enabled = true;
            }


        }

        private void cboFormat_SelectedIndexChanged(object sender, EventArgs e)
        {
            switch (cboFormat.Text)
            {
                case "BMP":
                    objFormat = ImageFormat.Bmp;
                    break;
                case "GIF":
                    objFormat = ImageFormat.Gif;
                    break;
                case "ICO":
                    objFormat = ImageFormat.Icon;
                    break;
                case "JPG":
                    objFormat = ImageFormat.Jpeg;
                    break;
                case "PNG":
                    objFormat = ImageFormat.Png;
                    break;
                case "WMF":
                    objFormat = ImageFormat.Wmf;
                    break;
            }
        }

        private void btnMakeAVI_MouseHover(object sender, EventArgs e)
        {
            ToolTip1.SetToolTip(this.btnMakeAVI, "Using " + cboFormat.Text + " files, located in " + lnkPath.Text);
        }

        public void myErrorHandler(object sender, Exception e)
        {
            MessageBox.Show("Whoops! " + Environment.NewLine + e.ToString() + Environment.NewLine + Environment.NewLine + "...occurred in object:" + Environment.NewLine + sender, "Hugo says...", MessageBoxButtons.OK);
        }

        private void txtResetFrameCounter_Leave(object sender, EventArgs e)
        {
            intFrameCount = Convert.ToInt32(txtResetFrameCounter.Text);
        }

        private void chkDateTime_CheckedChanged(object sender, EventArgs e)
        {
            if (chkAddDateTime.Checked)
                EnableDateTime = true;
            else
                EnableDateTime = false;
        }

        private void txtResetFrameCounter_DoubleClick(object sender, EventArgs e)
        {
            txtResetFrameCounter.Text = "1";
        }
    }
}
