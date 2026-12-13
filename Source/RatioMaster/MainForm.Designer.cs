namespace RatioMaster_source
{
    partial class MainForm
    {

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        internal void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            menu = new System.Windows.Forms.MenuStrip();
            newToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            currentToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            removeToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            renameToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            startToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            manualUpdateToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            stopToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            allRatioMastersToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            startToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            stopToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            updateToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            setUploadSpeedToToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            setDownloadSpeedToToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            clearAllLogsToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            sessionsToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            loadSessionToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            loadSessionAndStartToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            saveCurrentSessionToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            saveCurrentSessionToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            settingsToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            chkMinimize = new System.Windows.Forms.ToolStripMenuItem();
            checkShowTrayBaloon = new System.Windows.Forms.ToolStripMenuItem();
            saveSettingsFromCurrentTabToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            closeToTrayToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            enable24hformat = new System.Windows.Forms.ToolStripMenuItem();
            helpToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            aboutToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            goToProgramPageToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            goToAuthorPageToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            goToGitHubPageToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            jOINToOurForumPleaseToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            exitToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            trayIcon = new System.Windows.Forms.NotifyIcon(components);
            menuRightClickTray = new System.Windows.Forms.ContextMenuStrip(components);
            restoreToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripMenuItem1 = new System.Windows.Forms.ToolStripSeparator();
            goToProgramSiteToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            goToGitHubPageToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripMenuItem3 = new System.Windows.Forms.ToolStripSeparator();
            aboutToolStripMenuItem1 = new System.Windows.Forms.ToolStripMenuItem();
            toolStripMenuItem2 = new System.Windows.Forms.ToolStripSeparator();
            toolStripMenuItem4 = new System.Windows.Forms.ToolStripMenuItem();
            tab = new System.Windows.Forms.TabControl();
            lblCurrentVersion = new System.Windows.Forms.ToolStripStatusLabel();
            txtVersion = new System.Windows.Forms.ToolStripStatusLabel();
            lblLocalVersion = new System.Windows.Forms.ToolStripStatusLabel();
            txtLocal = new System.Windows.Forms.ToolStripStatusLabel();
            lblRemoteVersion = new System.Windows.Forms.ToolStripStatusLabel();
            txtRemote = new System.Windows.Forms.ToolStripStatusLabel();
            Status = new System.Windows.Forms.StatusStrip();
            toolStripStatusLabel1 = new System.Windows.Forms.ToolStripStatusLabel();
            txtReleaseDate = new System.Windows.Forms.ToolStripStatusLabel();
            toolStripStatusLabel2 = new System.Windows.Forms.ToolStripStatusLabel();
            lblTabs = new System.Windows.Forms.ToolStripStatusLabel();
            toolStripStatusLabel4 = new System.Windows.Forms.ToolStripStatusLabel();
            lblIp = new System.Windows.Forms.ToolStripStatusLabel();
            lblCodedBy = new System.Windows.Forms.ToolStripStatusLabel();
            saveSession = new System.Windows.Forms.SaveFileDialog();
            loadSession = new System.Windows.Forms.OpenFileDialog();
            menu.SuspendLayout();
            menuRightClickTray.SuspendLayout();
            Status.SuspendLayout();
            SuspendLayout();
            // 
            // menu
            // 
            menu.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { newToolStripMenuItem, currentToolStripMenuItem, allRatioMastersToolStripMenuItem, sessionsToolStripMenuItem, settingsToolStripMenuItem, helpToolStripMenuItem, jOINToOurForumPleaseToolStripMenuItem, exitToolStripMenuItem });
            menu.Location = new System.Drawing.Point(0, 0);
            menu.Name = "menu";
            menu.Padding = new System.Windows.Forms.Padding(7, 2, 0, 2);
            menu.Size = new System.Drawing.Size(1119, 24);
            menu.TabIndex = 0;
            menu.Text = "Menu";
            // 
            // newToolStripMenuItem
            // 
            newToolStripMenuItem.Name = "newToolStripMenuItem";
            newToolStripMenuItem.ShortcutKeys = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.T;
            newToolStripMenuItem.Size = new System.Drawing.Size(109, 20);
            newToolStripMenuItem.Text = "New RatioMaster";
            newToolStripMenuItem.Click += newToolStripMenuItem_Click;
            // 
            // currentToolStripMenuItem
            // 
            currentToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { removeToolStripMenuItem, renameToolStripMenuItem, startToolStripMenuItem, manualUpdateToolStripMenuItem, stopToolStripMenuItem });
            currentToolStripMenuItem.Name = "currentToolStripMenuItem";
            currentToolStripMenuItem.Size = new System.Drawing.Size(125, 20);
            currentToolStripMenuItem.Text = "Current RatioMaster";
            // 
            // removeToolStripMenuItem
            // 
            removeToolStripMenuItem.Name = "removeToolStripMenuItem";
            removeToolStripMenuItem.ShortcutKeys = System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.W;
            removeToolStripMenuItem.Size = new System.Drawing.Size(154, 22);
            removeToolStripMenuItem.Text = "Close";
            removeToolStripMenuItem.Click += removeCurrentToolStripMenuItem_Click;
            // 
            // renameToolStripMenuItem
            // 
            renameToolStripMenuItem.Name = "renameToolStripMenuItem";
            renameToolStripMenuItem.Size = new System.Drawing.Size(154, 22);
            renameToolStripMenuItem.Text = "Rename";
            renameToolStripMenuItem.Click += renameCurrentToolStripMenuItem_Click;
            // 
            // startToolStripMenuItem
            // 
            startToolStripMenuItem.Name = "startToolStripMenuItem";
            startToolStripMenuItem.Size = new System.Drawing.Size(154, 22);
            startToolStripMenuItem.Text = "Start";
            startToolStripMenuItem.Click += startToolStripMenuItem_Click;
            // 
            // manualUpdateToolStripMenuItem
            // 
            manualUpdateToolStripMenuItem.Name = "manualUpdateToolStripMenuItem";
            manualUpdateToolStripMenuItem.Size = new System.Drawing.Size(154, 22);
            manualUpdateToolStripMenuItem.Text = "Manual update";
            manualUpdateToolStripMenuItem.Click += manualUpdateToolStripMenuItem_Click;
            // 
            // stopToolStripMenuItem
            // 
            stopToolStripMenuItem.Name = "stopToolStripMenuItem";
            stopToolStripMenuItem.Size = new System.Drawing.Size(154, 22);
            stopToolStripMenuItem.Text = "Stop";
            stopToolStripMenuItem.Click += stopToolStripMenuItem_Click;
            // 
            // allRatioMastersToolStripMenuItem
            // 
            allRatioMastersToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { startToolStripMenuItem1, stopToolStripMenuItem1, updateToolStripMenuItem, setUploadSpeedToToolStripMenuItem, setDownloadSpeedToToolStripMenuItem, clearAllLogsToolStripMenuItem });
            allRatioMastersToolStripMenuItem.Name = "allRatioMastersToolStripMenuItem";
            allRatioMastersToolStripMenuItem.Size = new System.Drawing.Size(107, 20);
            allRatioMastersToolStripMenuItem.Text = "All RatioMasters ";
            // 
            // startToolStripMenuItem1
            // 
            startToolStripMenuItem1.Name = "startToolStripMenuItem1";
            startToolStripMenuItem1.Size = new System.Drawing.Size(194, 22);
            startToolStripMenuItem1.Text = "Start";
            startToolStripMenuItem1.Click += startToolStripMenuItem1_Click;
            // 
            // stopToolStripMenuItem1
            // 
            stopToolStripMenuItem1.Name = "stopToolStripMenuItem1";
            stopToolStripMenuItem1.Size = new System.Drawing.Size(194, 22);
            stopToolStripMenuItem1.Text = "Stop";
            stopToolStripMenuItem1.Click += stopToolStripMenuItem1_Click;
            // 
            // updateToolStripMenuItem
            // 
            updateToolStripMenuItem.Name = "updateToolStripMenuItem";
            updateToolStripMenuItem.Size = new System.Drawing.Size(194, 22);
            updateToolStripMenuItem.Text = "Update";
            updateToolStripMenuItem.Click += updateToolStripMenuItem_Click;
            // 
            // setUploadSpeedToToolStripMenuItem
            // 
            setUploadSpeedToToolStripMenuItem.Name = "setUploadSpeedToToolStripMenuItem";
            setUploadSpeedToToolStripMenuItem.Size = new System.Drawing.Size(194, 22);
            setUploadSpeedToToolStripMenuItem.Text = "Set upload speed to";
            setUploadSpeedToToolStripMenuItem.Click += setUploadSpeedToToolStripMenuItem_Click;
            // 
            // setDownloadSpeedToToolStripMenuItem
            // 
            setDownloadSpeedToToolStripMenuItem.Name = "setDownloadSpeedToToolStripMenuItem";
            setDownloadSpeedToToolStripMenuItem.Size = new System.Drawing.Size(194, 22);
            setDownloadSpeedToToolStripMenuItem.Text = "Set download speed to";
            setDownloadSpeedToToolStripMenuItem.Click += setDownloadSpeedToToolStripMenuItem_Click;
            // 
            // clearAllLogsToolStripMenuItem
            // 
            clearAllLogsToolStripMenuItem.Name = "clearAllLogsToolStripMenuItem";
            clearAllLogsToolStripMenuItem.Size = new System.Drawing.Size(194, 22);
            clearAllLogsToolStripMenuItem.Text = "Clear all logs";
            clearAllLogsToolStripMenuItem.Click += clearAllLogsToolStripMenuItem_Click;
            // 
            // sessionsToolStripMenuItem
            // 
            sessionsToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { loadSessionToolStripMenuItem, loadSessionAndStartToolStripMenuItem, saveCurrentSessionToolStripMenuItem, saveCurrentSessionToolStripMenuItem1 });
            sessionsToolStripMenuItem.Name = "sessionsToolStripMenuItem";
            sessionsToolStripMenuItem.Size = new System.Drawing.Size(63, 20);
            sessionsToolStripMenuItem.Text = "Sessions";
            // 
            // loadSessionToolStripMenuItem
            // 
            loadSessionToolStripMenuItem.Name = "loadSessionToolStripMenuItem";
            loadSessionToolStripMenuItem.Size = new System.Drawing.Size(230, 22);
            loadSessionToolStripMenuItem.Text = "Load session";
            loadSessionToolStripMenuItem.Click += loadSessionToolStripMenuItem_Click;
            // 
            // loadSessionAndStartToolStripMenuItem
            // 
            loadSessionAndStartToolStripMenuItem.Name = "loadSessionAndStartToolStripMenuItem";
            loadSessionAndStartToolStripMenuItem.Size = new System.Drawing.Size(230, 22);
            loadSessionAndStartToolStripMenuItem.Text = "Load session and Start";
            loadSessionAndStartToolStripMenuItem.Click += loadSessionAndStartToolStripMenuItem_Click;
            // 
            // saveCurrentSessionToolStripMenuItem
            // 
            saveCurrentSessionToolStripMenuItem.Name = "saveCurrentSessionToolStripMenuItem";
            saveCurrentSessionToolStripMenuItem.Size = new System.Drawing.Size(230, 22);
            saveCurrentSessionToolStripMenuItem.Text = "Stop and Save current session";
            saveCurrentSessionToolStripMenuItem.Click += saveCurrentSessionToolStripMenuItem_Click;
            // 
            // saveCurrentSessionToolStripMenuItem1
            // 
            saveCurrentSessionToolStripMenuItem1.Name = "saveCurrentSessionToolStripMenuItem1";
            saveCurrentSessionToolStripMenuItem1.Size = new System.Drawing.Size(230, 22);
            saveCurrentSessionToolStripMenuItem1.Text = "Save current session";
            saveCurrentSessionToolStripMenuItem1.Click += saveCurrentSessionToolStripMenuItem1_Click;
            // 
            // settingsToolStripMenuItem
            // 
            settingsToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { chkMinimize, checkShowTrayBaloon, saveSettingsFromCurrentTabToolStripMenuItem, closeToTrayToolStripMenuItem, enable24hformat });
            settingsToolStripMenuItem.Name = "settingsToolStripMenuItem";
            settingsToolStripMenuItem.Size = new System.Drawing.Size(61, 20);
            settingsToolStripMenuItem.Text = "Settings";
            // 
            // chkMinimize
            // 
            chkMinimize.Checked = true;
            chkMinimize.CheckOnClick = true;
            chkMinimize.CheckState = System.Windows.Forms.CheckState.Checked;
            chkMinimize.Name = "chkMinimize";
            chkMinimize.Size = new System.Drawing.Size(232, 22);
            chkMinimize.Text = "Minimize to tray";
            // 
            // checkShowTrayBaloon
            // 
            checkShowTrayBaloon.CheckOnClick = true;
            checkShowTrayBaloon.Name = "checkShowTrayBaloon";
            checkShowTrayBaloon.Size = new System.Drawing.Size(232, 22);
            checkShowTrayBaloon.Text = "Show baloon";
            // 
            // saveSettingsFromCurrentTabToolStripMenuItem
            // 
            saveSettingsFromCurrentTabToolStripMenuItem.Name = "saveSettingsFromCurrentTabToolStripMenuItem";
            saveSettingsFromCurrentTabToolStripMenuItem.Size = new System.Drawing.Size(232, 22);
            saveSettingsFromCurrentTabToolStripMenuItem.Text = "Save settings from current tab";
            saveSettingsFromCurrentTabToolStripMenuItem.Click += saveSettingsFromCurrentTabToolStripMenuItem_Click;
            // 
            // closeToTrayToolStripMenuItem
            // 
            closeToTrayToolStripMenuItem.CheckOnClick = true;
            closeToTrayToolStripMenuItem.Name = "closeToTrayToolStripMenuItem";
            closeToTrayToolStripMenuItem.Size = new System.Drawing.Size(232, 22);
            closeToTrayToolStripMenuItem.Text = "Close to tray";
            // 
            // enable24hformat
            // 
            enable24hformat.CheckOnClick = true;
            enable24hformat.Name = "enable24hformat";
            enable24hformat.Size = new System.Drawing.Size(232, 22);
            enable24hformat.Text = "Enable 24h format";
            enable24hformat.Click += enable24hformat_Click;
            // 
            // helpToolStripMenuItem
            // 
            helpToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { aboutToolStripMenuItem, goToProgramPageToolStripMenuItem1, goToAuthorPageToolStripMenuItem1, goToGitHubPageToolStripMenuItem1 });
            helpToolStripMenuItem.Name = "helpToolStripMenuItem";
            helpToolStripMenuItem.Size = new System.Drawing.Size(44, 20);
            helpToolStripMenuItem.Text = "Help";
            // 
            // aboutToolStripMenuItem
            // 
            aboutToolStripMenuItem.Name = "aboutToolStripMenuItem";
            aboutToolStripMenuItem.Size = new System.Drawing.Size(198, 22);
            aboutToolStripMenuItem.Text = "About RatioMaster.NET";
            aboutToolStripMenuItem.Click += aboutToolStripMenuItem_Click;
            // 
            // goToProgramPageToolStripMenuItem1
            // 
            goToProgramPageToolStripMenuItem1.Name = "goToProgramPageToolStripMenuItem1";
            goToProgramPageToolStripMenuItem1.Size = new System.Drawing.Size(198, 22);
            goToProgramPageToolStripMenuItem1.Text = "Go to program page";
            //goToProgramPageToolStripMenuItem1.Click += goToProgramPageToolStripMenuItem_Click;
            // 
            // goToAuthorPageToolStripMenuItem1
            // 
            goToAuthorPageToolStripMenuItem1.Name = "goToAuthorPageToolStripMenuItem1";
            goToAuthorPageToolStripMenuItem1.Size = new System.Drawing.Size(198, 22);
            goToAuthorPageToolStripMenuItem1.Text = "Go to author page";
            //goToAuthorPageToolStripMenuItem1.Click += goToAuthorPageToolStripMenuItem_Click;
            // 
            // goToGitHubPageToolStripMenuItem1
            // 
            goToGitHubPageToolStripMenuItem1.Name = "goToGitHubPageToolStripMenuItem1";
            goToGitHubPageToolStripMenuItem1.Size = new System.Drawing.Size(198, 22);
            goToGitHubPageToolStripMenuItem1.Text = "Go to GitHub";
            //goToGitHubPageToolStripMenuItem1.Click += goToGitHubPageToolStripMenuItem_Click;
            // 
            // jOINToOurForumPleaseToolStripMenuItem
            // 
            jOINToOurForumPleaseToolStripMenuItem.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            jOINToOurForumPleaseToolStripMenuItem.Name = "jOINToOurForumPleaseToolStripMenuItem";
            jOINToOurForumPleaseToolStripMenuItem.Size = new System.Drawing.Size(153, 20);
            jOINToOurForumPleaseToolStripMenuItem.Text = "We need your donation :)";
            //jOINToOurForumPleaseToolStripMenuItem.Click += jOINToOurForumPleaseToolStripMenuItem_Click;
            // 
            // exitToolStripMenuItem
            // 
            exitToolStripMenuItem.Name = "exitToolStripMenuItem";
            exitToolStripMenuItem.Size = new System.Drawing.Size(37, 20);
            exitToolStripMenuItem.Text = "Exit";
            exitToolStripMenuItem.Click += exitToolStripMenuItem_Click;
            // 
            // trayIcon
            // 
            trayIcon.BalloonTipIcon = System.Windows.Forms.ToolTipIcon.Info;
            trayIcon.BalloonTipTitle = "RatioMaster.NET";
            trayIcon.ContextMenuStrip = menuRightClickTray;
            trayIcon.Icon = (System.Drawing.Icon)resources.GetObject("trayIcon.Icon");
            trayIcon.Text = "RatioMaster.NET";
            trayIcon.BalloonTipClicked += trayIcon_BalloonTipClicked;
            trayIcon.BalloonTipClosed += trayIcon_BalloonTipClosed;
            trayIcon.BalloonTipShown += trayIcon_BalloonTipShown;
            trayIcon.MouseDoubleClick += trayIcon_MouseDoubleClick;
            trayIcon.MouseMove += trayIcon_MouseMove;
            // 
            // menuRightClickTray
            // 
            menuRightClickTray.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { restoreToolStripMenuItem, toolStripMenuItem1, goToProgramSiteToolStripMenuItem, goToGitHubPageToolStripMenuItem, toolStripMenuItem3, aboutToolStripMenuItem1, toolStripMenuItem2, toolStripMenuItem4 });
            menuRightClickTray.Name = "menuRightClickTray";
            menuRightClickTray.Size = new System.Drawing.Size(174, 132);
            // 
            // restoreToolStripMenuItem
            // 
            restoreToolStripMenuItem.Name = "restoreToolStripMenuItem";
            restoreToolStripMenuItem.Size = new System.Drawing.Size(173, 22);
            restoreToolStripMenuItem.Text = "Restore";
            restoreToolStripMenuItem.Click += restoreToolStripMenuItem_Click;
            // 
            // toolStripMenuItem1
            // 
            toolStripMenuItem1.Name = "toolStripMenuItem1";
            toolStripMenuItem1.Size = new System.Drawing.Size(170, 6);
            // 
            // goToProgramSiteToolStripMenuItem
            // 
            goToProgramSiteToolStripMenuItem.Name = "goToProgramSiteToolStripMenuItem";
            goToProgramSiteToolStripMenuItem.Size = new System.Drawing.Size(173, 22);
            goToProgramSiteToolStripMenuItem.Text = "Go to program site";
            goToProgramSiteToolStripMenuItem.Click += goToProgramSiteToolStripMenuItem_Click;
            // 
            // goToGitHubPageToolStripMenuItem
            // 
            goToGitHubPageToolStripMenuItem.Name = "goToGitHubPageToolStripMenuItem";
            goToGitHubPageToolStripMenuItem.Size = new System.Drawing.Size(173, 22);
            goToGitHubPageToolStripMenuItem.Text = "Go to GitHub";
            //goToGitHubPageToolStripMenuItem.Click += goToGitHubPageToolStripMenuItem_Click;
            // 
            // toolStripMenuItem3
            // 
            toolStripMenuItem3.Name = "toolStripMenuItem3";
            toolStripMenuItem3.Size = new System.Drawing.Size(170, 6);
            // 
            // aboutToolStripMenuItem1
            // 
            aboutToolStripMenuItem1.Name = "aboutToolStripMenuItem1";
            aboutToolStripMenuItem1.Size = new System.Drawing.Size(173, 22);
            aboutToolStripMenuItem1.Text = "About";
            aboutToolStripMenuItem1.Click += aboutToolStripMenuItem1_Click;
            // 
            // toolStripMenuItem2
            // 
            toolStripMenuItem2.Name = "toolStripMenuItem2";
            toolStripMenuItem2.Size = new System.Drawing.Size(170, 6);
            // 
            // toolStripMenuItem4
            // 
            toolStripMenuItem4.Name = "toolStripMenuItem4";
            toolStripMenuItem4.Size = new System.Drawing.Size(173, 22);
            toolStripMenuItem4.Text = "EXIT";
            toolStripMenuItem4.Click += toolStripMenuItem4_Click;
            // 
            // tab
            // 
            tab.Dock = System.Windows.Forms.DockStyle.Fill;
            tab.Location = new System.Drawing.Point(0, 24);
            tab.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tab.Name = "tab";
            tab.SelectedIndex = 0;
            tab.Size = new System.Drawing.Size(1119, 531);
            tab.TabIndex = 1;
            tab.SelectedIndexChanged += tab_TabIndexChanged;
            tab.MouseDoubleClick += renameCurrentTab_MouseDoubleClick;
            // 
            // lblCurrentVersion
            // 
            lblCurrentVersion.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblCurrentVersion.Name = "lblCurrentVersion";
            lblCurrentVersion.Size = new System.Drawing.Size(51, 17);
            lblCurrentVersion.Text = "Version:";
            // 
            // txtVersion
            // 
            txtVersion.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            txtVersion.Name = "txtVersion";
            txtVersion.Size = new System.Drawing.Size(36, 17);
            txtVersion.Text = "error";
            // 
            // lblLocalVersion
            // 
            lblLocalVersion.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblLocalVersion.Name = "lblLocalVersion";
            lblLocalVersion.Size = new System.Drawing.Size(38, 17);
            lblLocalVersion.Text = "Local:";
            // 
            // txtLocal
            // 
            txtLocal.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            txtLocal.Name = "txtLocal";
            txtLocal.Size = new System.Drawing.Size(36, 17);
            txtLocal.Text = "error";
            // 
            // lblRemoteVersion
            // 
            lblRemoteVersion.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblRemoteVersion.Name = "lblRemoteVersion";
            lblRemoteVersion.Size = new System.Drawing.Size(55, 17);
            lblRemoteVersion.Text = "Remote:";
            // 
            // txtRemote
            // 
            txtRemote.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            txtRemote.Name = "txtRemote";
            txtRemote.Size = new System.Drawing.Size(36, 17);
            txtRemote.Text = "error";
            // 
            // Status
            // 
            Status.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { lblCurrentVersion, txtVersion, lblLocalVersion, txtLocal, toolStripStatusLabel1, txtReleaseDate, lblRemoteVersion, txtRemote, toolStripStatusLabel2, lblTabs, toolStripStatusLabel4, lblIp, lblCodedBy });
            Status.Location = new System.Drawing.Point(0, 555);
            Status.Name = "Status";
            Status.Padding = new System.Windows.Forms.Padding(1, 0, 16, 0);
            Status.Size = new System.Drawing.Size(1119, 22);
            Status.TabIndex = 2;
            Status.Text = "Status";
            // 
            // toolStripStatusLabel1
            // 
            toolStripStatusLabel1.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            toolStripStatusLabel1.Name = "toolStripStatusLabel1";
            toolStripStatusLabel1.Size = new System.Drawing.Size(81, 17);
            toolStripStatusLabel1.Text = "Release date:";
            // 
            // txtReleaseDate
            // 
            txtReleaseDate.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            txtReleaseDate.Name = "txtReleaseDate";
            txtReleaseDate.Size = new System.Drawing.Size(36, 17);
            txtReleaseDate.Text = "error";
            // 
            // toolStripStatusLabel2
            // 
            toolStripStatusLabel2.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            toolStripStatusLabel2.Name = "toolStripStatusLabel2";
            toolStripStatusLabel2.Size = new System.Drawing.Size(79, 17);
            toolStripStatusLabel2.Text = "Tabs opened:";
            // 
            // lblTabs
            // 
            lblTabs.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblTabs.Name = "lblTabs";
            lblTabs.Size = new System.Drawing.Size(14, 17);
            lblTabs.Text = "0";
            // 
            // toolStripStatusLabel4
            // 
            toolStripStatusLabel4.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            toolStripStatusLabel4.Name = "toolStripStatusLabel4";
            toolStripStatusLabel4.Size = new System.Drawing.Size(52, 17);
            toolStripStatusLabel4.Text = "Local IP:";
            // 
            // lblIp
            // 
            lblIp.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblIp.Name = "lblIp";
            lblIp.Size = new System.Drawing.Size(58, 17);
            lblIp.Text = "127.0.0.1";
            // 
            // lblCodedBy
            // 
            lblCodedBy.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Bold);
            lblCodedBy.Name = "lblCodedBy";
            lblCodedBy.Size = new System.Drawing.Size(530, 17);
            lblCodedBy.Spring = true;
            lblCodedBy.Text = "Coded by: Nikolay.IT © 2005-2016";
            lblCodedBy.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            //lblCodedBy.Click += lblCodedBy_Click;
            // 
            // saveSession
            // 
            saveSession.Filter = "Sessions|*.session";
            saveSession.FileOk += saveSession_FileOk;
            // 
            // loadSession
            // 
            loadSession.Filter = "Sessions|*.session";
            loadSession.FileOk += loadSession_FileOk;
            // 
            // MainForm
            // 
            AllowDrop = true;
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(1119, 577);
            Controls.Add(tab);
            Controls.Add(Status);
            Controls.Add(menu);
            Icon = (System.Drawing.Icon)resources.GetObject("$this.Icon");
            MainMenuStrip = menu;
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            MaximizeBox = false;
            MaximumSize = new System.Drawing.Size(1135, 616);
            MinimumSize = new System.Drawing.Size(1135, 616);
            Name = "MainForm";
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "error";
            FormClosing += MainForm_FormClosing;
            Load += MainForm_Load;
            DragDrop += MainForm_DragDrop;
            DragEnter += MainForm_DragEnter;
            Move += MainForm_Move;
            Resize += MainForm_Resize;
            menu.ResumeLayout(false);
            menu.PerformLayout();
            menuRightClickTray.ResumeLayout(false);
            Status.ResumeLayout(false);
            Status.PerformLayout();
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        internal System.Windows.Forms.MenuStrip menu;
        internal System.Windows.Forms.ToolStripMenuItem newToolStripMenuItem;
        internal System.Windows.Forms.ToolStripMenuItem exitToolStripMenuItem;
        internal System.Windows.Forms.NotifyIcon trayIcon;
        internal System.Windows.Forms.ToolStripMenuItem settingsToolStripMenuItem;
        internal System.Windows.Forms.ToolStripMenuItem chkMinimize;
        internal System.Windows.Forms.ContextMenuStrip menuRightClickTray;
        internal System.Windows.Forms.ToolStripMenuItem restoreToolStripMenuItem;
        internal System.Windows.Forms.ToolStripSeparator toolStripMenuItem1;
        internal System.Windows.Forms.ToolStripMenuItem goToProgramSiteToolStripMenuItem;
        internal System.Windows.Forms.ToolStripMenuItem goToGitHubPageToolStripMenuItem;
        internal System.Windows.Forms.ToolStripSeparator toolStripMenuItem3;
        internal System.Windows.Forms.ToolStripMenuItem toolStripMenuItem4;
        internal System.Windows.Forms.ToolStripMenuItem checkShowTrayBaloon;
        internal System.Windows.Forms.TabControl tab;
        internal System.Windows.Forms.ToolStripMenuItem jOINToOurForumPleaseToolStripMenuItem;
        internal System.Windows.Forms.ToolStripStatusLabel lblCurrentVersion;
        internal System.Windows.Forms.ToolStripStatusLabel txtVersion;
        internal System.Windows.Forms.ToolStripStatusLabel lblLocalVersion;
        internal System.Windows.Forms.ToolStripStatusLabel txtLocal;
        internal System.Windows.Forms.ToolStripStatusLabel lblRemoteVersion;
        internal System.Windows.Forms.ToolStripStatusLabel txtRemote;
        internal System.Windows.Forms.StatusStrip Status;
        private System.Windows.Forms.ToolStripMenuItem aboutToolStripMenuItem1;
        private System.Windows.Forms.ToolStripSeparator toolStripMenuItem2;
        private System.ComponentModel.IContainer components;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusLabel1;
        private System.Windows.Forms.ToolStripStatusLabel txtReleaseDate;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusLabel2;
        private System.Windows.Forms.ToolStripStatusLabel lblTabs;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusLabel4;
        private System.Windows.Forms.ToolStripStatusLabel lblIp;
        private System.Windows.Forms.ToolStripMenuItem currentToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem renameToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem removeToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem sessionsToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem loadSessionToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem saveCurrentSessionToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem startToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem manualUpdateToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem stopToolStripMenuItem;
        private System.Windows.Forms.SaveFileDialog saveSession;
        private System.Windows.Forms.OpenFileDialog loadSession;
        private System.Windows.Forms.ToolStripMenuItem loadSessionAndStartToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem helpToolStripMenuItem;
        internal System.Windows.Forms.ToolStripMenuItem aboutToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem goToProgramPageToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem goToAuthorPageToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem goToGitHubPageToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem saveCurrentSessionToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem allRatioMastersToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem startToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem stopToolStripMenuItem1;
        private System.Windows.Forms.ToolStripMenuItem updateToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem setUploadSpeedToToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem setDownloadSpeedToToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem saveSettingsFromCurrentTabToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem clearAllLogsToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem closeToTrayToolStripMenuItem;
        private System.Windows.Forms.ToolStripStatusLabel lblCodedBy;
        private System.Windows.Forms.ToolStripMenuItem enable24hformat;
    }
}