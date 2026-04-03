using System.Runtime.InteropServices;
using System.Security.Principal;

namespace PCaffeinated;

static partial class Program
{
    // --- P/Invoke ---

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.U4)]
    private static partial uint SetThreadExecutionState(
        [MarshalAs(UnmanagedType.U4)] uint esFlags);

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr schemeGuid);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid subGroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid subGroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid subGroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid subGroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr hMem);

    // --- Constants ---

    const uint ES_CONTINUOUS       = 0x80000000;
    const uint ES_SYSTEM_REQUIRED  = 0x00000001;
    const uint ES_DISPLAY_REQUIRED = 0x00000002;

    const uint LID_DO_NOTHING = 0;
    const uint LID_SLEEP      = 1;

    // Power setting GUIDs (SUB_BUTTONS subgroup, LIDACTION setting)
    static readonly Guid SubButtonsGuid = new("4f971e89-eebd-4455-a8de-9e59040e7347");
    static readonly Guid LidActionGuid  = new("5ca83367-6e45-459f-a27b-476b1d01c936");

    // Toggle button colors: active = Windows blue, inactive = system default
    static readonly Color ToggleActiveBack   = Color.FromArgb(0, 120, 215);
    static readonly Color ToggleActiveBorder = Color.FromArgb(0,  84, 153);

    [STAThread]
    static void Main()
    {
        // Single instance enforcement
        using var mutex = new Mutex(true, "PCaffeinatedApp_UniqueInstance", out bool isNew);
        if (!isNew) return;

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        bool preventDisplaySleep = true;
        bool preventLidSleep     = false;
        bool isExiting           = false;
        bool isAdmin             = new WindowsPrincipal(WindowsIdentity.GetCurrent())
                                       .IsInRole(WindowsBuiltInRole.Administrator);

        // Saved before overwriting — restored when lid prevention is disabled or app exits
        uint savedAcLidAction = LID_SLEEP;
        uint savedDcLidAction = LID_SLEEP;

        // --- Core helpers ---

        void ApplyExecutionState()
        {
            uint flags = ES_CONTINUOUS | ES_SYSTEM_REQUIRED;
            if (preventDisplaySleep) flags |= ES_DISPLAY_REQUIRED;
            SetThreadExecutionState(flags);
        }

        bool ApplyLidSetting(bool prevent)
        {
            PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr);
            var scheme   = Marshal.PtrToStructure<Guid>(ptr);
            var subGroup = SubButtonsGuid;  // local copy required for ref param
            var setting  = LidActionGuid;
            LocalFree(ptr);

            if (prevent)
            {
                // Read into locals first — only commit to saved fields if both writes succeed,
                // to avoid corrupting the restore values on a partial failure.
                PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, out uint currentAc);
                PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, out uint currentDc);

                uint r1 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, LID_DO_NOTHING);
                uint r2 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, LID_DO_NOTHING);

                if (r1 != 0 || r2 != 0)
                {
                    // Roll back the AC write if it succeeded but DC failed.
                    if (r1 == 0) PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, currentAc);
                    return false;
                }

                savedAcLidAction = currentAc;
                savedDcLidAction = currentDc;
            }
            else
            {
                uint r1 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, savedAcLidAction);
                uint r2 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subGroup, ref setting, savedDcLidAction);
                if (r1 != 0 || r2 != 0) return false;
            }

            PowerSetActiveScheme(IntPtr.Zero, ref scheme);
            return true;
        }

        // Applies visual active/inactive state to a toggle button
        void StyleToggle(CheckBox cb)
        {
            if (cb.Checked && cb.Enabled)
            {
                cb.BackColor = ToggleActiveBack;
                cb.ForeColor = Color.White;
                cb.FlatAppearance.BorderColor = ToggleActiveBorder;
                cb.FlatAppearance.BorderSize  = 1;
            }
            else
            {
                cb.BackColor = SystemColors.Control;
                cb.ForeColor = cb.Enabled ? SystemColors.ControlText : SystemColors.GrayText;
                cb.FlatAppearance.BorderColor = SystemColors.ControlDark;
                cb.FlatAppearance.BorderSize  = 1;
            }
        }

        ApplyExecutionState();

        // --- Settings form controls ---

        var btnDisplaySleep = new CheckBox
        {
            Text       = "Prevent display from sleeping",
            Appearance = Appearance.Button,
            FlatStyle  = FlatStyle.Flat,
            Dock       = DockStyle.Fill,
            TextAlign  = ContentAlignment.MiddleCenter,
            Margin     = new Padding(0, 0, 0, 8),  // gap below before next toggle
        };

        var btnLidSleep = new CheckBox
        {
            Text       = isAdmin
                             ? "Prevent sleep when lid is closed"
                             : "Prevent sleep when lid is closed  (requires admin)",
            Appearance = Appearance.Button,
            FlatStyle  = FlatStyle.Flat,
            Dock       = DockStyle.Fill,
            TextAlign  = ContentAlignment.MiddleCenter,
            Enabled    = isAdmin,
            Margin     = new Padding(0, 0, 0, 0),
        };

        // Set initial visual state
        StyleToggle(btnDisplaySleep);
        StyleToggle(btnLidSleep);

        btnDisplaySleep.CheckedChanged += (s, e) => StyleToggle(btnDisplaySleep);
        btnLidSleep.CheckedChanged     += (s, e) => StyleToggle(btnLidSleep);

        var btnOK = new Button
        {
            Text   = "OK",
            Width  = 80,
            Height = 26,
            Margin = new Padding(0, 1, 6, 1),
        };

        var btnCancel = new Button
        {
            Text   = "Cancel",
            Width  = 80,
            Height = 26,
            Margin = new Padding(0, 1, 0, 1),
        };

        // Right-aligned button row: RightToLeft flow, Cancel added first (rightmost), OK second
        var buttonRow = new FlowLayoutPanel
        {
            Dock          = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents  = false,
        };
        buttonRow.Controls.Add(btnCancel);
        buttonRow.Controls.Add(btnOK);

        // TableLayoutPanel replaces absolute pixel positioning — scales correctly with DPI
        // Row heights: toggle1=40 (32px btn + 8px gap), toggle2=42 (32px btn + 10px gap), buttons=28
        // Client height: 10 (pad) + 40 + 42 + 28 + 10 (pad) = 130
        var layout = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            Padding     = new Padding(10),
            RowCount    = 3,
            ColumnCount = 1,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.Controls.Add(btnDisplaySleep, 0, 0);
        layout.Controls.Add(btnLidSleep,     0, 1);
        layout.Controls.Add(buttonRow,       0, 2);

        var settingsForm = new Form
        {
            Text            = "PCaffeinated",
            ClientSize      = new Size(286, 130),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox     = false,
            MinimizeBox     = false,
            ShowInTaskbar   = false,
            StartPosition   = FormStartPosition.CenterScreen,
            AcceptButton    = btnOK,
            CancelButton    = btnCancel,
            AutoScaleMode   = AutoScaleMode.Dpi,
        };
        settingsForm.Controls.Add(layout);

        // Closing the window just hides it (doesn't exit the app)
        settingsForm.FormClosing += (s, e) =>
        {
            if (!isExiting)
            {
                e.Cancel = true;
                settingsForm.Hide();
            }
        };

        // Auto-hide when focus moves to any other window
        settingsForm.Deactivate += (s, e) =>
        {
            if (!isExiting) settingsForm.Hide();
        };

        void ShowSettings()
        {
            btnDisplaySleep.Checked = preventDisplaySleep;
            btnLidSleep.Checked     = preventLidSleep;
            settingsForm.Show();
            settingsForm.BringToFront();
        }

        // --- Tray icon ---

        Icon appIcon;
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch { appIcon = SystemIcons.Application; }

        using var trayIcon = new NotifyIcon
        {
            Text    = "PCaffeinated — system awake",
            Icon    = appIcon,
            Visible = true
        };

        // Reflects current active flags in the tray tooltip (max 63 chars)
        void UpdateTrayTooltip()
        {
            var active = new List<string> { "system" };
            if (preventDisplaySleep) active.Add("display");
            if (preventLidSleep)     active.Add("lid");
            trayIcon.Text = active.Count == 1
                ? "PCaffeinated — system awake"
                : $"PCaffeinated — {string.Join(" + ", active)} awake";
        }

        UpdateTrayTooltip();  // sync tooltip with initial state

        var menuSettings = new ToolStripMenuItem("Settings");
        var menuExit     = new ToolStripMenuItem("Exit");
        var contextMenu  = new ContextMenuStrip();
        contextMenu.Items.Add(menuSettings);
        contextMenu.Items.Add(new ToolStripSeparator());
        contextMenu.Items.Add(menuExit);
        trayIcon.ContextMenuStrip = contextMenu;

        // --- Event handlers ---

        trayIcon.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                if (settingsForm.Visible) settingsForm.Hide();
                else ShowSettings();
            }
        };

        menuSettings.Click += (s, e) => ShowSettings();

        btnOK.Click += (s, e) =>
        {
            bool newLidSleep = btnLidSleep.Checked;
            bool lidFailed   = false;

            if (newLidSleep != preventLidSleep)
            {
                if (!ApplyLidSetting(newLidSleep))
                {
                    btnLidSleep.Checked = preventLidSleep;  // revert toggle
                    lidFailed = true;
                }
                else
                {
                    preventLidSleep = newLidSleep;
                }
            }

            preventDisplaySleep = btnDisplaySleep.Checked;
            ApplyExecutionState();
            UpdateTrayTooltip();
            settingsForm.Hide();  // hide before any MessageBox to avoid Deactivate interference

            if (lidFailed)
            {
                MessageBox.Show(
                    "Could not change lid close behavior.\nTry running PCaffeinated as Administrator.",
                    "PCaffeinated", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        btnCancel.Click += (s, e) => settingsForm.Hide();

        menuExit.Click += (s, e) =>
        {
            var result = MessageBox.Show(
                "Are you sure you want to quit?\n\nThis will allow your computer to sleep.",
                "PCaffeinated",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (result == DialogResult.Yes)
            {
                isExiting = true;
                SetThreadExecutionState(ES_CONTINUOUS);          // reset power state
                if (preventLidSleep) ApplyLidSetting(false);     // restore original lid behavior
                trayIcon.Visible = false;
                Application.Exit();
            }
        };

        Application.Run();
    }
}
