using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EsisRobloxManager
{
    public class MainForm : Form
    {
        // Dark Bloxstrap-style palette
        private readonly Color BgMain = Color.FromArgb(15, 17, 21);
        private readonly Color BgSidebar = Color.FromArgb(20, 23, 29);
        private readonly Color BgCard = Color.FromArgb(23, 26, 33);
        private readonly Color BgInput = Color.FromArgb(12, 14, 18);
        private readonly Color BorderCol = Color.FromArgb(43, 49, 62);
        private readonly Color TextMain = Color.FromArgb(244, 245, 247);
        private readonly Color TextMuted = Color.FromArgb(154, 163, 178);
        private readonly Color Accent = Color.FromArgb(59, 130, 246);
        private readonly Color Danger = Color.FromArgb(239, 68, 68);
        private readonly Color Success = Color.FromArgb(34, 197, 94);
        private readonly Color Warn = Color.FromArgb(245, 158, 11);

        private readonly RobloxClient _client = new RobloxClient();
        private RobloxUser _user = null;
        private AssetInfo _targetAsset = null;
        private List<OutfitMatch> _matches = new List<OutfitMatch>();
        private List<RobloxInstall> _installs = new List<RobloxInstall>();
        private volatile bool _stopRequested = false;
        private volatile bool _busy = false;

        // Sidebar controls
        private Button _navLauncher;
        private Button _navCleaner;
        private Button _navAccount;
        private Button _navLog;
        private Label _statusDot;
        private Label _statusText;

        // Pages
        private Panel _pageLauncher;
        private Panel _pageCleaner;
        private Panel _pageAccount;
        private Panel _pageLog;

        // Launcher controls
        private ComboBox _installCombo;
        private Label _installPathLabel;
        private Button _multiRobloxBtn;
        private Label _multiRobloxStatus;

        // Cleaner controls
        private TextBox _assetInput;
        private Button _scanBtn;
        private Button _stopBtn;
        private Label _assetLabel;
        private ProgressBar _progressBar;
        private Label _progressLabel;
        private ListView _outfitList;
        private Button _backupBtn;
        private Button _testOneBtn;
        private Button _removeBtn;

        // Account controls
        private TextBox _cookieInput;
        private Label _accountInfoLabel;
        private ListBox _savedAccountsList;
        private List<SavedAccount> _savedAccounts = new List<SavedAccount>();
        private string _pendingCookie = "";

        // Log controls
        private TextBox _logBox;

        public MainForm()
        {
            Text = "Esi's Roblox Manager";
            Size = new Size(980, 660);
            MinimumSize = new Size(860, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgMain;
            ForeColor = TextMain;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            try
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "app.ico");
                if (File.Exists(icoPath)) Icon = new Icon(icoPath);
            }
            catch { }

            _client.OnLog = AppendLog;

            BuildLayout();
            LoadRobloxInstalls();
            RefreshSavedAccountsUI();
            SwitchPage("launcher");

            FormClosing += delegate { MultiRobloxManager.Disable(); };

            // Load saved DPAPI cookie on startup
            string saved = CookieStore.LoadCookie();
            if (!string.IsNullOrEmpty(saved))
            {
                _pendingCookie = saved;
                _client.SetCookie(saved);
                CheckLoginAsync();
            }
            else if (_savedAccounts.Count > 0)
            {
                _pendingCookie = _savedAccounts[0].Cookie;
                _client.SetCookie(_savedAccounts[0].Cookie);
                CheckLoginAsync();
            }
            else
            {
                UpdateStatus(false, "Not signed in");
            }
        }

        private void BuildLayout()
        {
            // Sidebar
            Panel sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 225,
                BackColor = BgSidebar
            };

            // Brand header
            Panel brand = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = BgSidebar };
            PictureBox pic = new PictureBox
            {
                Location = new Point(16, 18),
                Size = new Size(44, 44),
                SizeMode = PictureBoxSizeMode.Zoom
            };
            try
            {
                string pngPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icon.png");
                if (File.Exists(pngPath)) pic.Image = Image.FromFile(pngPath);
            }
            catch { }

            Label title = new Label
            {
                Text = "Esi's Roblox\nManager",
                Location = new Point(70, 18),
                Size = new Size(145, 44),
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = TextMain
            };
            brand.Controls.Add(pic);
            brand.Controls.Add(title);

            // Nav container
            Panel navWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 10, 10, 10) };
            _navLauncher = MakeNavButton("  Roblox Launcher", 0, delegate { SwitchPage("launcher"); });
            _navCleaner = MakeNavButton("  Outfit Cleaner", 48, delegate { SwitchPage("cleaner"); });
            _navAccount = MakeNavButton("  Account", 96, delegate { SwitchPage("account"); });
            _navLog = MakeNavButton("  Activity Log", 144, delegate { SwitchPage("log"); });
            navWrap.Controls.Add(_navLauncher);
            navWrap.Controls.Add(_navCleaner);
            navWrap.Controls.Add(_navAccount);
            navWrap.Controls.Add(_navLog);

            // Bottom status pill
            Panel statusBar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(16, 18, 24) };
            _statusDot = new Label
            {
                Text = "●",
                Location = new Point(16, 17),
                Size = new Size(18, 20),
                ForeColor = Warn,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            _statusText = new Label
            {
                Text = "Checking...",
                Location = new Point(36, 17),
                Size = new Size(176, 20),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.8f, FontStyle.Regular)
            };
            statusBar.Controls.Add(_statusDot);
            statusBar.Controls.Add(_statusText);

            sidebar.Controls.Add(navWrap);
            sidebar.Controls.Add(statusBar);
            sidebar.Controls.Add(brand);

            // Content host
            Panel host = new Panel { Dock = DockStyle.Fill, BackColor = BgMain, Padding = new Padding(24) };

            _pageLauncher = BuildLauncherPage();
            _pageCleaner = BuildCleanerPage();
            _pageAccount = BuildAccountPage();
            _pageLog = BuildLogPage();

            host.Controls.Add(_pageLauncher);
            host.Controls.Add(_pageCleaner);
            host.Controls.Add(_pageAccount);
            host.Controls.Add(_pageLog);

            Controls.Add(host);
            Controls.Add(sidebar);
        }

        private Button MakeNavButton(string text, int top, EventHandler onClick)
        {
            Button btn = new Button
            {
                Text = text,
                Location = new Point(10, top),
                Size = new Size(205, 40),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = BgSidebar,
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 9.8f, FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(30, 35, 46);
            btn.Click += onClick;
            return btn;
        }

        private Button MakeActionButton(string text, Color bg, int width)
        {
            Button btn = new Button
            {
                Text = text,
                Size = new Size(width, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        private Panel MakeCard(int y, int height)
        {
            return new Panel
            {
                Location = new Point(0, y),
                Size = new Size(690, height),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = BgCard,
                Padding = new Padding(18)
            };
        }

        private void SwitchPage(string name)
        {
            _pageLauncher.Visible = (name == "launcher");
            _pageCleaner.Visible = (name == "cleaner");
            _pageAccount.Visible = (name == "account");
            _pageLog.Visible = (name == "log");

            Color activeBg = Color.FromArgb(34, 42, 58);
            _navLauncher.BackColor = (name == "launcher") ? activeBg : BgSidebar;
            _navLauncher.ForeColor = (name == "launcher") ? TextMain : TextMuted;
            _navCleaner.BackColor = (name == "cleaner") ? activeBg : BgSidebar;
            _navCleaner.ForeColor = (name == "cleaner") ? TextMain : TextMuted;
            _navAccount.BackColor = (name == "account") ? activeBg : BgSidebar;
            _navAccount.ForeColor = (name == "account") ? TextMain : TextMuted;
            _navLog.BackColor = (name == "log") ? activeBg : BgSidebar;
            _navLog.ForeColor = (name == "log") ? TextMain : TextMuted;
        }

        private Panel BuildLauncherPage()
        {
            Panel page = new Panel { Dock = DockStyle.Fill, BackColor = BgMain };

            Label header = new Label
            {
                Text = "Roblox Launcher",
                Location = new Point(0, 0),
                Size = new Size(500, 34),
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = TextMain
            };
            Label sub = new Label
            {
                Text = "Launch Roblox Player, Bloxstrap, or Fishstrap and jump straight to your avatar & outfits.",
                Location = new Point(0, 34),
                Size = new Size(660, 22),
                ForeColor = TextMuted
            };

            Panel card = MakeCard(74, 185);
            Label lbl = new Label { Text = "Detected Installation", Location = new Point(18, 16), Size = new Size(260, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _installCombo = new ComboBox
            {
                Location = new Point(18, 42),
                Size = new Size(460, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgInput,
                ForeColor = TextMain,
                FlatStyle = FlatStyle.Flat
            };
            _installCombo.SelectedIndexChanged += delegate
            {
                if (_installCombo.SelectedIndex >= 0 && _installCombo.SelectedIndex < _installs.Count)
                {
                    _installPathLabel.Text = _installs[_installCombo.SelectedIndex].ExecutablePath;
                }
            };

            Button refreshBtn = MakeActionButton("Refresh", Color.FromArgb(40, 47, 60), 96);
            refreshBtn.Location = new Point(490, 38);
            refreshBtn.Click += delegate { LoadRobloxInstalls(); };

            _installPathLabel = new Label
            {
                Text = "Searching...",
                Location = new Point(18, 76),
                Size = new Size(640, 20),
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular)
            };

            Button launchBtn = MakeActionButton("Launch Roblox", Accent, 175);
            launchBtn.Location = new Point(18, 118);
            launchBtn.Height = 42;
            launchBtn.Click += delegate { LaunchSelectedInstall(); };

            Button openCleanerShortcut = MakeActionButton("Open Outfit Cleaner", Color.FromArgb(40, 47, 60), 175);
            openCleanerShortcut.Location = new Point(205, 118);
            openCleanerShortcut.Height = 42;
            openCleanerShortcut.Click += delegate { SwitchPage("cleaner"); };

            card.Controls.Add(lbl);
            card.Controls.Add(_installCombo);
            card.Controls.Add(refreshBtn);
            card.Controls.Add(_installPathLabel);
            card.Controls.Add(launchBtn);
            card.Controls.Add(openCleanerShortcut);

            Panel multiCard = MakeCard(272, 118);
            Label multiTitle = new Label { Text = "Multi-Roblox (Multiple Accounts at Once)", Location = new Point(18, 14), Size = new Size(360, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _multiRobloxStatus = new Label
            {
                Text = "OFF — Close any open Roblox windows first, then turn ON to launch multiple accounts at once.",
                Location = new Point(18, 38),
                Size = new Size(645, 22),
                ForeColor = TextMuted
            };
            _multiRobloxBtn = MakeActionButton("Enable Multi-Roblox", Color.FromArgb(40, 47, 60), 190);
            _multiRobloxBtn.Location = new Point(18, 68);
            _multiRobloxBtn.Click += delegate { ToggleMultiRoblox(); };
            multiCard.Controls.Add(multiTitle);
            multiCard.Controls.Add(_multiRobloxStatus);
            multiCard.Controls.Add(_multiRobloxBtn);

            Panel linksCard = MakeCard(406, 118);
            Label linksTitle = new Label { Text = "Quick Roblox Links", Location = new Point(18, 16), Size = new Size(260, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            Button bHome = MakeActionButton("Roblox Home", Color.FromArgb(35, 41, 53), 130);
            bHome.Location = new Point(18, 48);
            bHome.Click += delegate { OpenUrl("https://www.roblox.com/home"); };

            Button bAvatar = MakeActionButton("Avatar Editor", Color.FromArgb(35, 41, 53), 130);
            bAvatar.Location = new Point(158, 48);
            bAvatar.Click += delegate { OpenUrl("https://www.roblox.com/my/avatar"); };

            Button bInv = MakeActionButton("Inventory", Color.FromArgb(35, 41, 53), 120);
            bInv.Location = new Point(298, 48);
            bInv.Click += delegate { OpenUrl("https://www.roblox.com/users/inventory"); };

            Button bBackups = MakeActionButton("Backups Folder", Color.FromArgb(35, 41, 53), 135);
            bBackups.Location = new Point(428, 48);
            bBackups.Click += delegate { OpenUrl(CookieStore.BackupsDir); };

            linksCard.Controls.Add(linksTitle);
            linksCard.Controls.Add(bHome);
            linksCard.Controls.Add(bAvatar);
            linksCard.Controls.Add(bInv);
            linksCard.Controls.Add(bBackups);

            page.Controls.Add(header);
            page.Controls.Add(sub);
            page.Controls.Add(card);
            page.Controls.Add(multiCard);
            page.Controls.Add(linksCard);
            return page;
        }

        private Panel BuildCleanerPage()
        {
            Panel page = new Panel { Dock = DockStyle.Fill, BackColor = BgMain };

            Label header = new Label
            {
                Text = "Outfit Accessory Cleaner",
                Location = new Point(0, 0),
                Size = new Size(500, 34),
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = TextMain
            };
            Label sub = new Label
            {
                Text = "Enter an accessory ID or catalog link to safely unequip it from all your saved outfits.",
                Location = new Point(0, 34),
                Size = new Size(670, 22),
                ForeColor = TextMuted
            };

            Panel inputCard = MakeCard(68, 128);
            Label lbl = new Label { Text = "Accessory ID or Roblox Catalog URL", Location = new Point(18, 14), Size = new Size(360, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _assetInput = new TextBox
            {
                Location = new Point(18, 39),
                Size = new Size(445, 28),
                BackColor = BgInput,
                ForeColor = TextMain,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10f, FontStyle.Regular)
            };
            _scanBtn = MakeActionButton("Scan Outfits", Accent, 122);
            _scanBtn.Location = new Point(474, 35);
            _scanBtn.Click += delegate { StartScan(); };

            _stopBtn = MakeActionButton("Stop", Color.FromArgb(65, 72, 86), 72);
            _stopBtn.Location = new Point(602, 35);
            _stopBtn.Enabled = false;
            _stopBtn.Click += delegate { _stopRequested = true; };

            _assetLabel = new Label
            {
                Text = "Scanning is 100% read-only. You can back up and test on 1 outfit before updating the rest.",
                Location = new Point(18, 78),
                Size = new Size(650, 22),
                ForeColor = TextMuted
            };
            _progressBar = new ProgressBar { Location = new Point(18, 102), Size = new Size(455, 14), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _progressLabel = new Label { Text = "", Location = new Point(482, 99), Size = new Size(190, 20), ForeColor = TextMuted, TextAlign = ContentAlignment.MiddleRight };

            inputCard.Controls.Add(lbl);
            inputCard.Controls.Add(_assetInput);
            inputCard.Controls.Add(_scanBtn);
            inputCard.Controls.Add(_stopBtn);
            inputCard.Controls.Add(_assetLabel);
            inputCard.Controls.Add(_progressBar);
            inputCard.Controls.Add(_progressLabel);

            // Matched outfits list
            _outfitList = new ListView
            {
                Location = new Point(0, 210),
                Size = new Size(690, 310),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                BackColor = BgCard,
                ForeColor = TextMain,
                BorderStyle = BorderStyle.FixedSingle
            };
            _outfitList.Columns.Add("Outfit Name", 280);
            _outfitList.Columns.Add("Rig", 65);
            _outfitList.Columns.Add("Items", 95);
            _outfitList.Columns.Add("Status", 210);

            Panel actionBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = BgMain,
                Padding = new Padding(0, 8, 0, 0)
            };
            _backupBtn = MakeActionButton("Save Backup (.json)", Color.FromArgb(40, 47, 60), 165);
            _backupBtn.Location = new Point(0, 10);
            _backupBtn.Enabled = false;
            _backupBtn.Click += delegate { SaveBackup(); };

            _testOneBtn = MakeActionButton("Test on 1 Outfit First", Color.FromArgb(40, 47, 60), 175);
            _testOneBtn.Location = new Point(176, 10);
            _testOneBtn.Enabled = false;
            _testOneBtn.Click += delegate { StartRemoval(true); };

            _removeBtn = MakeActionButton("Remove from Selected", Danger, 190);
            _removeBtn.Location = new Point(362, 10);
            _removeBtn.Enabled = false;
            _removeBtn.Click += delegate { StartRemoval(false); };

            actionBar.Controls.Add(_backupBtn);
            actionBar.Controls.Add(_testOneBtn);
            actionBar.Controls.Add(_removeBtn);

            page.Controls.Add(actionBar);
            page.Controls.Add(_outfitList);
            page.Controls.Add(inputCard);
            page.Controls.Add(sub);
            page.Controls.Add(header);
            return page;
        }

        private Panel BuildAccountPage()
        {
            Panel page = new Panel { Dock = DockStyle.Fill, BackColor = BgMain };

            Label header = new Label
            {
                Text = "Roblox Accounts",
                Location = new Point(0, 0),
                Size = new Size(500, 34),
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = TextMain
            };
            Label sub = new Label
            {
                Text = "Save multiple Roblox accounts locally (Windows DPAPI encrypted) and switch with one click. Never share your cookie.",
                Location = new Point(0, 34),
                Size = new Size(680, 26),
                ForeColor = TextMuted
            };

            Panel card = MakeCard(68, 228);
            Label lbl = new Label { Text = "Add / Update Account — Method 1: .ROBLOSECURITY Cookie", Location = new Point(18, 14), Size = new Size(460, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _cookieInput = new TextBox
            {
                Location = new Point(18, 39),
                Size = new Size(645, 28),
                BackColor = BgInput,
                ForeColor = TextMain,
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true
            };

            Button saveBtn = MakeActionButton("Save & Sign In", Accent, 140);
            saveBtn.Location = new Point(18, 80);
            saveBtn.Click += delegate
            {
                string val = _cookieInput.Text.Trim();
                if (string.IsNullOrEmpty(val))
                {
                    MessageBox.Show("Paste your .ROBLOSECURITY cookie first.", "Esi's Roblox Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _pendingCookie = val;
                _client.SetCookie(val);
                CookieStore.SaveCookie(val);
                _cookieInput.Clear();
                CheckLoginAsync();
            };

            Button browserBtn = MakeActionButton("Method 2: Browser Guide", Color.FromArgb(40, 47, 60), 195);
            browserBtn.Location = new Point(168, 80);
            browserBtn.Click += delegate
            {
                OpenUrl("https://www.roblox.com/home");
                MessageBox.Show(
                    "Browser Sign-In Steps (safe, no scripts):\n\n" +
                    "1. Log in to the Roblox account in your browser (we just opened roblox.com).\n" +
                    "2. Press F12 to open DevTools.\n" +
                    "   • Firefox: click Storage → Cookies → https://www.roblox.com\n" +
                    "   • Chrome/Edge: click Application → Cookies → https://www.roblox.com\n" +
                    "3. Find .ROBLOSECURITY, double-click its Value, copy it, and paste it in this box!\n\n" +
                    "Note: Username/password login inside desktop apps is blocked by Roblox CAPTCHAs, so cookie sign-in is the safest method.",
                    "Sign In with Browser", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };

            Button testBtn = MakeActionButton("Check Login", Color.FromArgb(40, 47, 60), 120);
            testBtn.Location = new Point(373, 80);
            testBtn.Click += delegate { CheckLoginAsync(); };

            Button clearBtn = MakeActionButton("Sign Out", Danger, 110);
            clearBtn.Location = new Point(503, 80);
            clearBtn.Click += delegate
            {
                CookieStore.ClearCookie();
                _pendingCookie = "";
                _client.SetCookie("");
                _user = null;
                UpdateStatus(false, "Not signed in");
                _accountInfoLabel.Text = "Signed out of active session. (Saved accounts remain in the list below until you remove them.)";
                AppendLog("Signed out of active Roblox session.");
            };

            _accountInfoLabel = new Label
            {
                Text = "Never share your .ROBLOSECURITY cookie with anyone or paste it into untrusted websites.",
                Location = new Point(18, 134),
                Size = new Size(645, 72),
                ForeColor = TextMuted
            };

            card.Controls.Add(lbl);
            card.Controls.Add(_cookieInput);
            card.Controls.Add(saveBtn);
            card.Controls.Add(browserBtn);
            card.Controls.Add(testBtn);
            card.Controls.Add(clearBtn);
            card.Controls.Add(_accountInfoLabel);

            Panel savedCard = MakeCard(312, 210);
            Label savedTitle = new Label { Text = "Saved Accounts (Click to Switch)", Location = new Point(18, 14), Size = new Size(340, 20), ForeColor = TextMuted, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _savedAccountsList = new ListBox
            {
                Location = new Point(18, 40),
                Size = new Size(470, 148),
                BackColor = BgInput,
                ForeColor = TextMain,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.8f, FontStyle.Regular)
            };

            Button useAccountBtn = MakeActionButton("Switch Active", Accent, 155);
            useAccountBtn.Location = new Point(506, 40);
            useAccountBtn.Click += delegate
            {
                int idx = _savedAccountsList.SelectedIndex;
                if (idx < 0 || idx >= _savedAccounts.Count) return;
                SavedAccount acc = _savedAccounts[idx];
                _pendingCookie = acc.Cookie;
                _client.SetCookie(acc.Cookie);
                CookieStore.SaveCookie(acc.Cookie);
                AppendLog("Switching active account to @" + acc.Username + "...");
                CheckLoginAsync();
            };

            Button removeAccountBtn = MakeActionButton("Remove Saved", Danger, 155);
            removeAccountBtn.Location = new Point(506, 86);
            removeAccountBtn.Click += delegate
            {
                int idx = _savedAccountsList.SelectedIndex;
                if (idx < 0 || idx >= _savedAccounts.Count) return;
                SavedAccount acc = _savedAccounts[idx];
                AccountStore.Remove(acc.UserId);
                AppendLog("Removed saved account @" + acc.Username + ".");
                RefreshSavedAccountsUI();
            };

            savedCard.Controls.Add(savedTitle);
            savedCard.Controls.Add(_savedAccountsList);
            savedCard.Controls.Add(useAccountBtn);
            savedCard.Controls.Add(removeAccountBtn);

            page.Controls.Add(header);
            page.Controls.Add(sub);
            page.Controls.Add(card);
            page.Controls.Add(savedCard);
            return page;
        }

        private Panel BuildLogPage()
        {
            Panel page = new Panel { Dock = DockStyle.Fill, BackColor = BgMain };

            Label header = new Label
            {
                Text = "Activity Log",
                Location = new Point(0, 0),
                Size = new Size(400, 34),
                Font = new Font("Segoe UI", 17f, FontStyle.Bold),
                ForeColor = TextMain
            };

            Button copyBtn = MakeActionButton("Copy Log", Color.FromArgb(40, 47, 60), 110);
            copyBtn.Location = new Point(580, 2);
            copyBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copyBtn.Click += delegate
            {
                if (!string.IsNullOrEmpty(_logBox.Text)) Clipboard.SetText(_logBox.Text);
            };

            _logBox = new TextBox
            {
                Location = new Point(0, 48),
                Size = new Size(690, 520),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = BgCard,
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Consolas", 9.2f, FontStyle.Regular),
                BorderStyle = BorderStyle.FixedSingle
            };

            page.Controls.Add(header);
            page.Controls.Add(copyBtn);
            page.Controls.Add(_logBox);
            return page;
        }

        private void AppendLog(string message)
        {
            if (IsDisposed) return;
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + Environment.NewLine;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(delegate { AppendLogInternal(line); }));
            }
            else
            {
                AppendLogInternal(line);
            }
        }

        private void AppendLogInternal(string line)
        {
            if (_logBox != null) _logBox.AppendText(line);
        }

        private void UpdateStatus(bool ok, string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(delegate { UpdateStatus(ok, text); }));
                return;
            }
            _statusDot.ForeColor = ok ? Success : Warn;
            _statusText.Text = text;
        }

        private void LoadRobloxInstalls()
        {
            _installs = RobloxLocator.FindInstallations();
            _installCombo.Items.Clear();

            if (_installs.Count == 0)
            {
                _installCombo.Items.Add("No Roblox installation found");
                _installCombo.SelectedIndex = 0;
                _installPathLabel.Text = "Install Roblox Player, Bloxstrap, or Fishstrap and click Refresh.";
                return;
            }

            foreach (var inst in _installs)
            {
                _installCombo.Items.Add(inst.Label + "  (" + inst.Version + ")");
            }
            _installCombo.SelectedIndex = 0;
            _installPathLabel.Text = _installs[0].ExecutablePath;
            AppendLog("Found " + _installs.Count + " Roblox installation(s).");
        }

        private void LaunchSelectedInstall()
        {
            if (_installs.Count == 0 || _installCombo.SelectedIndex < 0)
            {
                OpenUrl("https://www.roblox.com/home");
                return;
            }
            try
            {
                RobloxInstall inst = _installs[_installCombo.SelectedIndex];
                Process.Start(inst.ExecutablePath);
                AppendLog("Launched " + inst.Label + ".");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not launch Roblox: " + ex.Message, "Esi's Roblox Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenUrl(string target)
        {
            try
            {
                Process.Start(target);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open: " + ex.Message, "Esi's Roblox Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ToggleMultiRoblox()
        {
            if (MultiRobloxManager.IsEnabled)
            {
                MultiRobloxManager.Disable();
                _multiRobloxBtn.Text = "Enable Multi-Roblox";
                _multiRobloxBtn.BackColor = Color.FromArgb(40, 47, 60);
                _multiRobloxStatus.Text = "OFF — Close any open Roblox windows first, then turn ON to launch multiple accounts at once.";
                _multiRobloxStatus.ForeColor = TextMuted;
                AppendLog("Multi-Roblox disabled.");
            }
            else
            {
                string msg;
                bool ok = MultiRobloxManager.Enable(out msg);
                if (ok)
                {
                    _multiRobloxBtn.Text = "Disable Multi-Roblox";
                    _multiRobloxBtn.BackColor = Success;
                    _multiRobloxStatus.Text = msg;
                    _multiRobloxStatus.ForeColor = Success;
                    AppendLog("Multi-Roblox ENABLED (holding ROBLOX_singletonMutex).");
                }
                else
                {
                    _multiRobloxStatus.Text = msg;
                    _multiRobloxStatus.ForeColor = Warn;
                    AppendLog("Multi-Roblox could not start: " + msg);
                    MessageBox.Show(msg, "Multi-Roblox", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void RefreshSavedAccountsUI()
        {
            _savedAccounts = AccountStore.LoadAll();
            if (_savedAccountsList == null) return;
            _savedAccountsList.Items.Clear();
            foreach (var acc in _savedAccounts)
            {
                _savedAccountsList.Items.Add(acc.DisplayName + " (@" + acc.Username + " — ID " + acc.UserId + ")");
            }
        }

        private void CheckLoginAsync()
        {
            UpdateStatus(false, "Checking login...");
            string cookieSnapshot = _pendingCookie;
            Task.Run(delegate
            {
                try
                {
                    RobloxUser u = _client.GetAuthenticatedUser();
                    _user = u;
                    if (!string.IsNullOrEmpty(cookieSnapshot))
                    {
                        AccountStore.SaveOrUpdate(u, cookieSnapshot);
                    }
                    UpdateStatus(true, "@" + u.Name);
                    AppendLog("Signed in as " + u.DisplayName + " (@" + u.Name + ", ID " + u.Id + ")");
                    BeginInvoke(new Action(delegate
                    {
                        RefreshSavedAccountsUI();
                        _accountInfoLabel.Text = "Connected as " + u.DisplayName + " (@" + u.Name + ", ID " + u.Id + "). Saved locally in your account list!";
                    }));
                }
                catch (Exception ex)
                {
                    _user = null;
                    UpdateStatus(false, "Not signed in");
                    AppendLog("Login check failed: " + ex.Message);
                    BeginInvoke(new Action(delegate
                    {
                        _accountInfoLabel.Text = "Login check failed: " + ex.Message;
                    }));
                }
            });
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _scanBtn.Enabled = !busy;
            _stopBtn.Enabled = busy;
            _assetInput.Enabled = !busy;
            _backupBtn.Enabled = !busy && _matches.Count > 0;
            _testOneBtn.Enabled = !busy && _matches.Count > 0;
            _removeBtn.Enabled = !busy && _matches.Count > 0;
        }

        private void StartScan()
        {
            if (_busy) return;
            if (_user == null)
            {
                MessageBox.Show("Please sign in on the Account tab first.", "Esi's Roblox Manager", MessageBoxButtons.OK, MessageBoxIcon.Information);
                SwitchPage("account");
                return;
            }

            string err;
            long assetId = RobloxClient.ParseAssetId(_assetInput.Text, out err);
            if (err != null)
            {
                MessageBox.Show(err, "Esi's Roblox Manager", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _stopRequested = false;
            _matches.Clear();
            _outfitList.Items.Clear();
            _progressBar.Value = 0;
            _assetLabel.Text = "Loading accessory details...";
            _progressLabel.Text = "";
            SetBusy(true);

            Task.Run(delegate
            {
                try
                {
                    AssetInfo info = _client.GetAssetInfo(assetId);
                    _targetAsset = info;
                    AppendLog("Target accessory: \"" + info.Name + "\" (ID " + info.AssetId + ")");

                    BeginInvoke(new Action(delegate
                    {
                        _assetLabel.Text = info.Name + " (ID " + info.AssetId + ") — listing editable outfits...";
                    }));

                    List<OutfitSummary> outfits = _client.GetAllEditableOutfits(_user.Id);
                    AppendLog("Found " + outfits.Count + " editable outfit(s) to scan.");

                    for (int i = 0; i < outfits.Count; i++)
                    {
                        if (_stopRequested)
                        {
                            AppendLog("Scan stopped by user.");
                            break;
                        }

                        OutfitSummary o = outfits[i];
                        int idx = i;
                        int pct = outfits.Count > 0 ? (int)Math.Round(((idx + 1) * 100.0) / outfits.Count) : 100;
                        BeginInvoke(new Action(delegate
                        {
                            _progressBar.Value = Math.Min(100, Math.Max(0, pct));
                            _progressLabel.Text = (idx + 1) + " / " + outfits.Count;
                        }));

                        try
                        {
                            OutfitDetailsResult dr = _client.GetOutfitDetails(o.Id);
                            int before, after, removed;
                            _client.BuildPayload(dr.RawDetails, assetId, out before, out after, out removed);
                            if (removed > 0)
                            {
                                var model = RobloxClient.UnwrapOutfitModel(dr.RawDetails);
                                var match = new OutfitMatch
                                {
                                    OutfitId = o.Id,
                                    Name = model.ContainsKey("name") ? Convert.ToString(model["name"]) : o.Name,
                                    ApiVersion = dr.ApiVersion,
                                    AvatarType = model.ContainsKey("playerAvatarType") ? Convert.ToString(model["playerAvatarType"]) : "?",
                                    BeforeCount = before,
                                    AfterCount = after,
                                    RemovedCount = removed,
                                    RawDetails = dr.RawDetails,
                                    Selected = true,
                                    Status = "Ready"
                                };
                                _matches.Add(match);

                                BeginInvoke(new Action(delegate
                                {
                                    ListViewItem lvi = new ListViewItem(match.Name);
                                    lvi.Checked = true;
                                    lvi.Tag = match;
                                    lvi.SubItems.Add(match.AvatarType);
                                    lvi.SubItems.Add(match.BeforeCount + " -> " + match.AfterCount);
                                    lvi.SubItems.Add("Ready");
                                    _outfitList.Items.Add(lvi);
                                }));
                            }
                        }
                        catch (Exception ex)
                        {
                            AppendLog("Skipped \"" + o.Name + "\" (" + o.Id + "): " + ex.Message);
                        }

                        if (i + 1 < outfits.Count && !_stopRequested) Thread.Sleep(240);
                    }

                    AppendLog("Scan complete: " + _matches.Count + " match(es) out of " + outfits.Count + " outfit(s).");
                    BeginInvoke(new Action(delegate
                    {
                        _assetLabel.Text = info.Name + " — found " + _matches.Count + " matching outfit(s) out of " + outfits.Count + ".";
                    }));
                }
                catch (Exception ex)
                {
                    AppendLog("Scan error: " + ex.Message);
                    BeginInvoke(new Action(delegate
                    {
                        MessageBox.Show(ex.Message, "Scan Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }));
                }
                finally
                {
                    BeginInvoke(new Action(delegate { SetBusy(false); }));
                }
            });
        }

        private void SaveBackup()
        {
            if (_matches.Count == 0) return;
            try
            {
                string json = _client.SerializeBackup(_user, _targetAsset, _matches);
                string fileName = "roblox-outfit-backup-" + (_targetAsset != null ? _targetAsset.AssetId.ToString() : "export") + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json";
                string fullPath = Path.Combine(CookieStore.BackupsDir, fileName);
                File.WriteAllText(fullPath, json);
                AppendLog("Saved backup: " + fullPath);
                MessageBox.Show("Backup saved to:\n" + fullPath, "Backup Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not save backup: " + ex.Message, "Backup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void StartRemoval(bool onlyOne)
        {
            if (_busy || _targetAsset == null) return;
            var targets = new List<ListViewItem>();
            foreach (ListViewItem lvi in _outfitList.Items)
            {
                OutfitMatch m = lvi.Tag as OutfitMatch;
                if (lvi.Checked && m != null && m.Status != "Removed & verified")
                {
                    targets.Add(lvi);
                }
            }
            if (targets.Count == 0) return;
            if (onlyOne) targets = new List<ListViewItem> { targets[0] };

            if (!onlyOne)
            {
                DialogResult dr = MessageBox.Show(
                    "Remove \"" + _targetAsset.Name + "\" from " + targets.Count + " selected outfit(s)?\n\nRecommended: click Save Backup (.json) first.",
                    "Confirm Removal", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;
            }

            _stopRequested = false;
            _progressBar.Value = 0;
            SetBusy(true);

            Task.Run(delegate
            {
                int verified = 0;
                int failed = 0;

                try
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        if (_stopRequested) break;
                        ListViewItem lvi = targets[i];
                        OutfitMatch m = (OutfitMatch)lvi.Tag;
                        int pct = (int)Math.Round(((i + 1) * 100.0) / targets.Count);

                        BeginInvoke(new Action(delegate
                        {
                            lvi.SubItems[3].Text = "Updating...";
                            _progressBar.Value = Math.Min(100, pct);
                            _progressLabel.Text = (i + 1) + " / " + targets.Count;
                        }));

                        try
                        {
                            int before, after, removed;
                            var payload = _client.BuildPayload(m.RawDetails, _targetAsset.AssetId, out before, out after, out removed);
                            _client.PatchOutfit(m.OutfitId, m.ApiVersion, payload);
                            Thread.Sleep(250);

                            OutfitDetailsResult afterRes = _client.GetOutfitDetails(m.OutfitId);
                            VerifyResult check = _client.VerifyOutfit(m.RawDetails, afterRes.RawDetails, _targetAsset.AssetId);
                            if (!check.Ok)
                            {
                                failed++;
                                string msg = string.Join(" ", check.Issues.ToArray());
                                m.Status = "Verify mismatch";
                                AppendLog("VERIFICATION FAILED for \"" + m.Name + "\": " + msg);
                                BeginInvoke(new Action(delegate { lvi.SubItems[3].Text = "Verify mismatch"; }));
                                break;
                            }

                            verified++;
                            m.Status = "Removed & verified";
                            m.RawDetails = afterRes.RawDetails;
                            AppendLog("OK Updated & verified \"" + m.Name + "\" (" + m.OutfitId + ").");
                            BeginInvoke(new Action(delegate
                            {
                                lvi.SubItems[3].Text = "Removed & verified";
                                lvi.Checked = false;
                            }));
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            m.Status = "Failed";
                            AppendLog("FAIL \"" + m.Name + "\" (" + m.OutfitId + "): " + ex.Message);
                            BeginInvoke(new Action(delegate { lvi.SubItems[3].Text = "Failed"; }));

                            if (onlyOne || (verified == 0 && failed >= 1))
                            {
                                BeginInvoke(new Action(delegate
                                {
                                    MessageBox.Show("Stopped for safety on \"" + m.Name + "\":\n\n" + ex.Message, "Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                }));
                                break;
                            }
                        }

                        if (i + 1 < targets.Count && !_stopRequested) Thread.Sleep(550);
                    }

                    if (onlyOne && verified == 1 && failed == 0)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            MessageBox.Show("Test passed! The outfit was updated and verified.\nCheck it in Roblox, then run Remove from Selected for the rest.", "Test Passed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }));
                    }
                    else if (!onlyOne && failed == 0 && verified > 0)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            MessageBox.Show("Done! Successfully updated & verified " + verified + " outfit(s).", "All Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }));
                    }
                }
                finally
                {
                    BeginInvoke(new Action(delegate { SetBusy(false); }));
                }
            });
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
