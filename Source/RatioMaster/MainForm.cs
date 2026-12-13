namespace RatioMaster_source
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Windows.Forms;
    using System.Xml;

    public partial class MainForm : Form
    {
        public static bool _24h_format_enabled;

        private readonly RMCollection<RM> data = new();

        private int items;
        private int allit;
        private bool trayIconBaloonIsUp;
        private VersionChecker versionChecker = new("");
        internal NewVersionForm verform = new();
        private string Log = "";

        internal MainForm()
        {
            InitializeComponent();
            Text = $"RatioMaster.NET {VersionChecker.PublicVersion}";
        }

        private void newToolStripMenuItem_Click(object sender, EventArgs e) => Add("");

        private void MainForm_Load(object sender, EventArgs e)
        {
            versionChecker = new VersionChecker(Log);
            //if (versionChecker.CheckNewVersion()) verform.ShowDialog();
            txtVersion.Text = VersionChecker.PublicVersion;
            txtRemote.Text = versionChecker.RemoteVersion;
            txtLocal.Text = VersionChecker.LocalVersion;
            txtReleaseDate.Text = VersionChecker.ReleaseDate;
            Log += versionChecker.Log;

            LoadSettings();
            Add("");
            lblIp.Text = Functions.GetIp();
        }

        private void aboutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using var about = new AboutForm(VersionChecker.PublicVersion);
            about.ShowDialog();
        }

        private void winRestore()
        {
            if (WindowState == FormWindowState.Minimized)
            {
                Show();
                WindowState = FormWindowState.Normal;
                trayIcon.Visible = false;
            }

            Activate();
            Focus();
        }

        private void MainForm_Move(object sender, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized && chkMinimize.Checked)
            {
                Hide();
                trayIcon.Visible = true;
            }
            else
            {
                Show();
            }
        }

        private bool forceExit;

        private void Exit()
        {
            if (GetCurrentRM() is RM current) SaveSettings(current);
            foreach (TabPage tabb in tab.TabPages)
            {
                if (tabb.Controls[0] is RM rm) rm.StopButton_Click(null, null);
            }

            forceExit = true;
            Application.Exit();
        }

        private RM GetCurrentRM() => tab.SelectedTab?.Controls[0] as RM;

        #region Tray items
        private void trayIcon_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) winRestore();
        }

        private void restoreToolStripMenuItem_Click(object sender, EventArgs e) => winRestore();

        private void trayIcon_MouseMove(object sender, MouseEventArgs e)
        {
            if (!checkShowTrayBaloon.Checked || trayIconBaloonIsUp) return;

            trayIcon.BalloonTipText = "";
            foreach (TabPage tabb in tab.TabPages)
            {
                try
                {
                    if (tabb.Controls[0] is RM rm)
                        trayIcon.BalloonTipText += $"{tabb.Text} - {rm.currentTorrentFile.Name}\n";
                }
                catch
                {
                    trayIcon.BalloonTipText += $"{tabb.Text} - Not opened!\n";
                }
            }

            trayIcon.ShowBalloonTip(0);
        }

        private void goToProgramSiteToolStripMenuItem_Click(object sender, EventArgs e) => Process.Start(Links.ProgramPage);
        private void toolStripMenuItem4_Click(object sender, EventArgs e) => Exit();
        private void trayIcon_BalloonTipClicked(object sender, EventArgs e) => trayIconBaloonIsUp = false;
        private void trayIcon_BalloonTipClosed(object sender, EventArgs e) => trayIconBaloonIsUp = false;
        private void trayIcon_BalloonTipShown(object sender, EventArgs e) => trayIconBaloonIsUp = true;
        private void exitToolStripMenuItem_Click(object sender, EventArgs e) => Exit();

        #endregion
        #region Tabs
        private void EditCurrent(string fileName)
        {
            GetCurrentRM()?.loadTorrentFileInfo(fileName);
        }

        private void Add(string fileName)
        {
            items++;
            allit++;
            var rm = new RM { Dock = DockStyle.Fill };
            data.Add(rm);

            var page = new TabPage($"RM {allit}") { Name = $"RM{items}" };
            page.Controls.Add(rm);

            tab.Controls.Add(page);
            tab.SelectedTab = page;
            lblTabs.Text = allit.ToString();

            if (!string.IsNullOrEmpty(fileName))
                GetCurrentRM()?.loadTorrentFileInfo(fileName);

            page.ToolTipText = "Double click to rename this tab";
            tab.ShowToolTips = true;
        }

        private void Remove()
        {
            if (tab.TabPages.Count < 2) return;
            int last = tab.SelectedIndex;
            if (tab.SelectedTab.Controls[0] is RM rm)
            {
                rm.StopButton_Click(null, null);
                allit--;
            }

            tab.TabPages.Remove(tab.SelectedTab);
            tab.SelectedIndex = last;
            lblTabs.Text = allit.ToString();
        }

        private void RenameTabs()
        {
            int curr = 0;
            foreach (TabPage thetab in tab.TabPages)
            {
                if (thetab.Text.Contains("RM "))
                {
                    curr++;
                    thetab.Text = $"RM {curr}";
                }
            }
        }

        private void renameCurrentToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using var prompt = new Prompt("Please select new tab name", "Type new tab name:", tab.SelectedTab.Text);
            if (prompt.ShowDialog() == DialogResult.OK) tab.SelectedTab.Text = prompt.Result;
        }

        private void renameCurrentTab_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            using var prompt = new Prompt("Please select new tab name", "Type new tab name:", tab.SelectedTab.Text);
            if (prompt.ShowDialog() == DialogResult.OK) tab.SelectedTab.Text = prompt.Result;
        }

        private void removeCurrentToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Remove();
            RenameTabs();
        }

        #endregion
        private void MainForm_Resize(object sender, EventArgs e)
        {
            // Tab control uses Dock.Fill, no manual sizing needed
        }

        /*private void goToProgramPageToolStripMenuItem_Click(object sender, EventArgs e) => Process.Start(Links.ProgramPage);
        private void goToGitHubPageToolStripMenuItem_Click(object sender, EventArgs e) => Process.Start(Links.GitHubPage);
        private void goToAuthorPageToolStripMenuItem_Click(object sender, EventArgs e) => Process.Start(Links.AuthorPage);
        private void jOINToOurForumPleaseToolStripMenuItem_Click(object sender, EventArgs e) => Process.Start(Links.PayPal);
        private void lblCodedBy_Click(object sender, EventArgs e) => Process.Start(Links.AuthorPage);*/

        private void LoadSettings()
        {
            var settings = SettingsManager.Load();
            checkShowTrayBaloon.Checked = settings.BalloonTip;
            chkMinimize.Checked = settings.MinimizeToTray;
            closeToTrayToolStripMenuItem.Checked = settings.CloseToTray;
        }

        private void SaveSettings(RM rmData)
        {
            try
            {
                var settings = new AppSettings
                {
                    Version = VersionChecker.PublicVersion,
                    NewValues = rmData.chkNewValues.Checked,
                    BalloonTip = checkShowTrayBaloon.Checked,
                    MinimizeToTray = chkMinimize.Checked,
                    CloseToTray = closeToTrayToolStripMenuItem.Checked,
                    Client = rmData.cmbClient.SelectedItem?.ToString() ?? "uTorrent",
                    ClientVersion = rmData.cmbVersion.SelectedItem?.ToString() ?? "3.3.2",
                    UploadRate = rmData.uploadRate.Text,
                    DownloadRate = rmData.downloadRate.Text,
                    Interval = rmData.interval.Text,
                    FileSize = rmData.fileSize.Text,
                    Directory = rmData.DefaultDirectory,
                    TCPListener = rmData.checkTCPListen.Checked,
                    ScrapeInfo = rmData.checkRequestScrap.Checked,
                    EnableLog = rmData.checkLogEnabled.Checked,

                    // Random values
                    RandomUpload = rmData.chkRandUP.Checked,
                    RandomDownload = rmData.chkRandDown.Checked,
                    MinRandUp = rmData.txtRandUpMin.Text,
                    MaxRandUp = rmData.txtRandUpMax.Text,
                    MinRandDown = rmData.txtRandDownMin.Text,
                    MaxRandDown = rmData.txtRandDownMax.Text,

                    // Custom values
                    CustomKey = rmData.customKey.Text,
                    CustomPeerID = rmData.customPeerID.Text,
                    CustomPeers = rmData.customPeersNum.Text,
                    CustomPort = rmData.customPort.Text,

                    // Stop after
                    StopWhen = rmData.cmbStopAfter.SelectedItem?.ToString() ?? "Never",
                    StopAfter = rmData.txtStopValue.Text,

                    // Proxy
                    ProxyType = rmData.comboProxyType.SelectedItem?.ToString() ?? "None",
                    ProxyHost = rmData.textProxyHost.Text,
                    ProxyUser = rmData.textProxyUser.Text,
                    ProxyPass = rmData.textProxyPass.Text,
                    ProxyPort = rmData.textProxyPort.Text,

                    // Random on next update
                    RandomUploadNext = rmData.checkRandomUpload.Checked,
                    RandomDownloadNext = rmData.checkRandomDownload.Checked,
                    MinRandUpNext = rmData.RandomUploadFrom.Text,
                    MaxRandUpNext = rmData.RandomUploadTo.Text,
                    MinRandDownNext = rmData.RandomDownloadFrom.Text,
                    MaxRandDownNext = rmData.RandomDownloadTo.Text,

                    IgnoreFailureReason = rmData.checkIgnoreFailureReason.Checked,
                    Enable24HFormat = _24h_format_enabled,
                };

                SettingsManager.Save(settings);
            }
            catch (Exception e)
            {
                Log += $"Error in SaveSettings(): {e.Message}\n";
            }
        }

        internal static long parseValidInt64(string str, long defVal)
            => long.TryParse(str, out var result) ? result : defVal;

        internal static int ParseValidInt(string str, int defVal)
            => int.TryParse(str, out var result) ? result : defVal;

        internal void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (forceExit) return;

            // Always exit when user clicks X — save settings and shut down
            Exit();
        }

        internal void aboutToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            using var about = new AboutForm(VersionChecker.PublicVersion);
            about.ShowDialog();
        }

        private void startToolStripMenuItem_Click(object sender, EventArgs e)
            => GetCurrentRM()?.StartButton_Click(null, null);

        private void manualUpdateToolStripMenuItem_Click(object sender, EventArgs e)
            => GetCurrentRM()?.manualUpdateButton_Click(null, null);

        private void stopToolStripMenuItem_Click(object sender, EventArgs e)
            => GetCurrentRM()?.StopButton_Click(null, null);

        #region Sessions
        private bool startthem;
        private bool stopthem;

        private static void AppendItem(XmlDocument doc, XmlElement parent, string value, string name)
        {
            var element = doc.CreateElement(name);
            element.InnerText = value;
            parent.AppendChild(element);
        }

        private static void NewMainItem(XmlDocument doc, XmlElement parent, RM data, string name)
        {
            AppendItem(doc, parent, name, "Name");
            var torrent = data.currentTorrent;
            AppendItem(doc, parent, torrent.filename ?? data.torrentFile.Text, "Address");
            AppendItem(doc, parent, data.trackerAddress.Text, "Tracker");
            AppendItem(doc, parent, data.uploadRate.Text, "UploadSpeed");
            AppendItem(doc, parent, data.chkRandUP.Checked.ToString(), "UploadRandom");
            AppendItem(doc, parent, data.txtRandUpMin.Text, "UploadRandMin");
            AppendItem(doc, parent, data.txtRandUpMax.Text, "UploadRandMax");
            AppendItem(doc, parent, data.downloadRate.Text, "DownloadSpeed");
            AppendItem(doc, parent, data.chkRandDown.Checked.ToString(), "DownloadRandom");
            AppendItem(doc, parent, data.txtRandDownMin.Text, "DownloadRandMin");
            AppendItem(doc, parent, data.txtRandDownMax.Text, "DownloadRandMax");
            AppendItem(doc, parent, data.cmbClient.SelectedItem.ToString(), "Client");
            AppendItem(doc, parent, data.cmbVersion.SelectedItem.ToString(), "Version");
            AppendItem(doc, parent, data.fileSize.Text, "Finished");
            AppendItem(doc, parent, data.cmbStopAfter.SelectedItem.ToString(), "StopType");
            AppendItem(doc, parent, data.txtStopValue.Text, "StopValue");
            AppendItem(doc, parent, data.customPort.Text, "Port");
            AppendItem(doc, parent, data.checkTCPListen.Checked.ToString(), "UseTCP");
            AppendItem(doc, parent, data.checkRequestScrap.Checked.ToString(), "UseScrape");
            AppendItem(doc, parent, data.comboProxyType.SelectedItem.ToString(), "ProxyType");
            AppendItem(doc, parent, data.textProxyUser.Text, "ProxyUser");
            AppendItem(doc, parent, data.textProxyPass.Text, "ProxyPass");
            AppendItem(doc, parent, data.textProxyHost.Text, "ProxyHost");
            AppendItem(doc, parent, data.textProxyPort.Text, "ProxyPort");
            AppendItem(doc, parent, data.checkRandomUpload.Checked.ToString(), "NextUpdateUpload");
            AppendItem(doc, parent, data.RandomUploadFrom.Text, "NextUpdateUploadFrom");
            AppendItem(doc, parent, data.RandomUploadTo.Text, "NextUpdateUploadTo");
            AppendItem(doc, parent, data.checkRandomDownload.Checked.ToString(), "NextUpdateDownload");
            AppendItem(doc, parent, data.RandomDownloadFrom.Text, "NextUpdateDownloadFrom");
            AppendItem(doc, parent, data.RandomDownloadTo.Text, "NextUpdateDownloadTo");
            AppendItem(doc, parent, data.checkIgnoreFailureReason.Checked.ToString(), "IgnoreFailureReason");
        }

        private void saveCurrentSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            stopthem = true;
            saveSession.ShowDialog();
        }

        private void loadSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            startthem = false;
            loadSession.ShowDialog();
        }

        private void loadSessionAndStartToolStripMenuItem_Click(object sender, EventArgs e)
        {
            startthem = true;
            loadSession.ShowDialog();
        }

        private void saveCurrentSessionToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            stopthem = false;
            saveSession.ShowDialog();
        }

        private void SaveSession(string path)
        {
            var doc = new XmlDocument();
            var main = doc.CreateElement("main");
            doc.AppendChild(main);
            foreach (TabPage tabb in tab.TabPages)
            {
                if (tabb.Controls[0] is RM rm)
                {
                    if (stopthem) rm.StopButton_Click(null, null);
                    var child = doc.CreateElement("RatioMaster");
                    main.AppendChild(child);
                    NewMainItem(doc, child, rm, tabb.Text);
                }
            }

            doc.Save(path);
        }

        private void LoadSession(string path)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            var root = doc.DocumentElement;
            foreach (XmlNode node in root.ChildNodes)
            {
                Add("");
                var rm = GetCurrentRM();
                tab.SelectedTab.Text = node["Name"].InnerText;
                rm.torrentFile.Text = node["Address"].InnerText;
                rm.openFileDialog1.FileName = node["Address"].InnerText;
                rm.openFileDialog1_FileOk(null, null);
                rm.trackerAddress.Text = node["Tracker"].InnerText;
                rm.uploadRate.Text = node["UploadSpeed"].InnerText;
                rm.txtRandUpMin.Text = node["UploadRandMin"].InnerText;
                rm.txtRandUpMax.Text = node["UploadRandMax"].InnerText;
                rm.downloadRate.Text = node["DownloadSpeed"].InnerText;
                rm.txtRandDownMin.Text = node["DownloadRandMin"].InnerText;
                rm.txtRandDownMax.Text = node["DownloadRandMax"].InnerText;
                rm.chkRandUP.Checked = bool.Parse(node["UploadRandom"].InnerText);
                rm.chkRandDown.Checked = bool.Parse(node["DownloadRandom"].InnerText);
                rm.cmbClient.SelectedItem = node["Client"].InnerText;
                rm.cmbVersion.SelectedItem = node["Version"].InnerText;
                rm.fileSize.Text = node["Finished"].InnerText;
                rm.cmbStopAfter.SelectedItem = node["StopType"].InnerText;
                rm.txtStopValue.Text = node["StopValue"].InnerText;
                rm.customPort.Text = node["Port"].InnerText;
                rm.checkTCPListen.Checked = bool.Parse(node["UseTCP"].InnerText);
                rm.checkRequestScrap.Checked = bool.Parse(node["UseScrape"].InnerText);
                rm.comboProxyType.SelectedItem = node["ProxyType"].InnerText;
                rm.textProxyUser.Text = node["ProxyUser"].InnerText;
                rm.textProxyPass.Text = node["ProxyPass"].InnerText;
                rm.textProxyHost.Text = node["ProxyHost"].InnerText;
                rm.textProxyPort.Text = node["ProxyPort"].InnerText;
                rm.checkRandomUpload.Checked = bool.Parse(node["NextUpdateUpload"].InnerText);
                rm.checkRandomDownload.Checked = bool.Parse(node["NextUpdateDownload"].InnerText);
                rm.RandomUploadFrom.Text = node["NextUpdateUploadFrom"].InnerText;
                rm.RandomUploadTo.Text = node["NextUpdateUploadTo"].InnerText;
                rm.RandomDownloadFrom.Text = node["NextUpdateDownloadFrom"].InnerText;
                rm.RandomDownloadTo.Text = node["NextUpdateDownloadTo"].InnerText;
                rm.checkIgnoreFailureReason.Checked = bool.Parse(node["IgnoreFailureReason"].InnerText);
                if (startthem) rm.StartButton_Click(null, null);
            }

            RenameTabs();
        }

        private void saveSession_FileOk(object sender, System.ComponentModel.CancelEventArgs e)
            => SaveSession(saveSession.FileName);

        private void loadSession_FileOk(object sender, System.ComponentModel.CancelEventArgs e)
            => LoadSession(loadSession.FileName);

        #endregion
        #region All RatioMasters menu
        private void ForEachRM(Action<RM> action)
        {
            foreach (TabPage tabb in tab.TabPages)
            {
                if (tabb.Controls[0] is RM rm) action(rm);
            }
        }

        private void startToolStripMenuItem1_Click(object sender, EventArgs e)
            => ForEachRM(rm => rm.StartButton_Click(null, null));

        private void stopToolStripMenuItem1_Click(object sender, EventArgs e)
            => ForEachRM(rm => rm.StopButton_Click(null, null));

        private void updateToolStripMenuItem_Click(object sender, EventArgs e)
            => ForEachRM(rm => rm.manualUpdateButton_Click(null, null));

        private void clearAllLogsToolStripMenuItem_Click(object sender, EventArgs e)
            => ForEachRM(rm => rm.clearLogButton_Click(null, null));

        private void setUploadSpeedToToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using var prompt = new Prompt("Please type valid integer value", "Type new upload speed for all tabs:", "100");
            if (prompt.ShowDialog() != DialogResult.OK) return;
            if (!int.TryParse(prompt.Result, out var value))
            {
                MessageBox.Show("Invalid value!\nTry again!", "Error");
                return;
            }

            ForEachRM(rm => rm.updateTextBox(rm.uploadRate, value.ToString()));
        }

        private void setDownloadSpeedToToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using var prompt = new Prompt("Please type valid integer value", "Type new download speed for all tabs:", "100");
            if (prompt.ShowDialog() != DialogResult.OK) return;
            if (!int.TryParse(prompt.Result, out var value))
            {
                MessageBox.Show("Invalid value!\nTry again!", "Error");
                return;
            }

            ForEachRM(rm => rm.updateTextBox(rm.downloadRate, value.ToString()));
        }

        #endregion
        private void saveSettingsFromCurrentTabToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (GetCurrentRM() is RM rm) SaveSettings(rm);
        }

        private void tab_TabIndexChanged(object sender, EventArgs e)
        {
        }

        private static string GetFileExtension(string file) => Path.GetExtension(file);

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop, false))
                e.Effect = DragDropEffects.All;
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            foreach (string fileName in (string[])e.Data.GetData(DataFormats.FileDrop))
            {
                var ext = GetFileExtension(fileName);
                if (ext == ".torrent")
                {
                    if (MessageBox.Show(
                        $"You have successfully loaded this torrent file:\n{fileName}\nDo you want to load this torrent file in a new tab?",
                        "File loaded!", MessageBoxButtons.YesNo) == DialogResult.Yes)
                        Add(fileName);
                    else
                        EditCurrent(fileName);
                }
                else if (ext == ".session")
                {
                    MessageBox.Show($"You have successfully loaded this session file:\n{fileName}", "File loaded!");
                    startthem = false;
                    LoadSession(fileName);
                }
            }
        }

        private void enable24hformat_Click(object sender, EventArgs e)
            => _24h_format_enabled = enable24hformat.Checked;
    }

    internal enum TabType
    {
        RatioMaster = 1,
        Unknown = 3,
    }
}