using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;

public sealed class Settings
{
    public List<string> Folders = new List<string>();
    public List<Usage> History = new List<Usage>();
    public bool UseCtrl; // Reads preferences from the first release.
    public int Shortcut;
}

public sealed class Usage
{
    public string Path;
    public int Count;
    public DateTime LastUsed;
}

sealed class Entry
{
    public string Path;
    public string DisplayName;
    public string Name { get { return DisplayName ?? System.IO.Path.GetFileNameWithoutExtension(Path); } }
    public override string ToString() { return Name; }
}

static class Catalog
{
    public static List<Entry> Scan(IEnumerable<string> folders)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), ".lnk", paths);
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), ".lnk", paths);
        Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"), ".lnk", paths);
        foreach (var folder in folders) Add(folder, ".exe", paths);
        var entries = paths.Select(p => new Entry { Path = p }).ToList();
        AddShellApps(entries);
        return entries;
    }

    static void AddShellApps(List<Entry> entries)
    {
        try
        {
            Type shellType = Type.GetTypeFromProgID("Shell.Application");
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic folder = shell.NameSpace("shell:AppsFolder");
            foreach (dynamic item in folder.Items())
            {
                string name = item.Name;
                string id = item.Path;
                if (!String.IsNullOrWhiteSpace(name) && !String.IsNullOrWhiteSpace(id))
                    entries.Add(new Entry { Path = @"shell:AppsFolder\" + id, DisplayName = name });
            }
        }
        catch (COMException) { }
    }

    static void Add(string root, string extension, HashSet<string> paths)
    {
        if (String.IsNullOrWhiteSpace(root)) return;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            try
            {
                foreach (var path in Directory.EnumerateFiles(directory))
                    if (System.IO.Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
                        paths.Add(path);
                foreach (var child in Directory.EnumerateDirectories(directory))
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                        pending.Push(child);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static IEnumerable<Entry> Search(IEnumerable<Entry> entries, string query, IEnumerable<Usage> history)
    {
        var uses = history.ToDictionary(u => u.Path, StringComparer.OrdinalIgnoreCase);
        return entries.Select(entry =>
        {
            Usage usage;
            uses.TryGetValue(entry.Path, out usage);
            return new { Entry = entry, Match = Match(entry.Name, query), Usage = usage };
        })
        .Where(row => row.Match >= 0 && (query.Length != 0 || row.Usage != null))
        .OrderBy(row => row.Match)
        .ThenByDescending(row => query.Length == 0 || row.Usage == null ? 0 : row.Usage.Count)
        .ThenByDescending(row => row.Usage == null ? DateTime.MinValue : row.Usage.LastUsed)
        .ThenBy(row => row.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(row => row.Entry.Path, StringComparer.OrdinalIgnoreCase)
        .Select(row => row.Entry);
    }

    static int Match(string name, string query)
    {
        if (query.Length == 0 || name.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 2;
        int matched = 0;
        foreach (char c in name)
            if (Char.ToUpperInvariant(c) == Char.ToUpperInvariant(query[matched]) && ++matched == query.Length)
                return 3;
        return -1;
    }
}

static class AppIcons
{
    const uint SmallIcon = 0x101; // SHGFI_ICON | SHGFI_SMALLICON

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    [DllImport("ole32.dll")]
    static extern int CoInitializeEx(IntPtr reserved, uint apartment);

    [DllImport("ole32.dll")]
    static extern void CoUninitialize();

    public static Bitmap Read(string path)
    {
        int initialized = CoInitializeEx(IntPtr.Zero, 0);
        try
        {
            ShellFileInfo info;
            SHGetFileInfo(path, 0, out info, (uint)Marshal.SizeOf(typeof(ShellFileInfo)), SmallIcon);
            if (info.Icon == IntPtr.Zero) return null;
            try
            {
                using (var icon = Icon.FromHandle(info.Icon)) return icon.ToBitmap();
            }
            finally { DestroyIcon(info.Icon); }
        }
        finally { if (initialized >= 0) CoUninitialize(); }
    }

    public static Icon CreateTrayIcon()
    {
        using (var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var background = new SolidBrush(Color.FromArgb(23, 48, 61)))
        using (var accent = new Pen(Color.FromArgb(122, 248, 193), 3.25f))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillEllipse(background, 1, 1, 30, 30);
            accent.StartCap = LineCap.Round;
            accent.EndCap = LineCap.Round;
            accent.LineJoin = LineJoin.Round;
            graphics.DrawEllipse(accent, 7, 8, 15, 15);
            graphics.DrawLine(accent, 19.5f, 20.5f, 25, 26);
            graphics.DrawLines(accent, new[] { new PointF(11, 15), new PointF(14, 18), new PointF(18, 13) });
            var handle = bitmap.GetHicon();
            try
            {
                using (var icon = Icon.FromHandle(handle)) return (Icon)icon.Clone();
            }
            finally { DestroyIcon(handle); }
        }
    }
}

sealed class Launcher : Form
{
    const int HotkeyMessage = 0x0312;
    const uint NoRepeat = 0x4000;
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern short VkKeyScan(char character);

    static readonly string[] ShortcutNames = { "", "Alt+Space", "Ctrl+Space", @"Win+\" };

    readonly string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QuickPick.settings.xml");
    readonly XmlSerializer serializer = new XmlSerializer(typeof(Settings));
    readonly TextBox query = new TextBox();
    readonly ListBox results = new ListBox();
    readonly Label status = new Label();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Icon trayIcon = AppIcons.CreateTrayIcon();
    readonly Dictionary<string, Bitmap> resultIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim iconReader = new SemaphoreSlim(1);
    int iconGeneration;
    readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 600000 };
    readonly Settings settings;
    List<Entry> entries = new List<Entry>();
    int scanVersion;
    int hotkey;
    bool exit;

    public Launcher()
    {
        settings = LoadSettings();
        Text = "QuickPick";
        ClientSize = new Size(560, 320);
        MinimumSize = new Size(380, 240);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        TopMost = true;
        Font = new Font("Segoe UI", 11);
        KeyPreview = true;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        query.Dock = DockStyle.Top;
        query.AccessibleName = "Search applications";
        results.Dock = DockStyle.Fill;
        results.IntegralHeight = false;
        results.DrawMode = DrawMode.OwnerDrawFixed;
        results.ItemHeight = Math.Max(Font.Height, SystemInformation.SmallIconSize.Height) + 8;
        results.DrawItem += DrawResult;
        results.AccessibleName = "Matching applications";
        status.Dock = DockStyle.Fill;
        status.AutoEllipsis = true;
        status.Font = new Font("Segoe UI", 9);
        layout.Controls.Add(query, 0, 0);
        layout.Controls.Add(results, 0, 1);
        layout.Controls.Add(status, 0, 2);
        Controls.Add(layout);
        query.TextChanged += delegate { UpdateResults(); };
        results.SelectedIndexChanged += delegate { UpdateStatus(); };
        results.DoubleClick += delegate { LaunchSelected(); };
        KeyDown += HandleKeys;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open QuickPick", null, delegate { OpenSearch(); });
        menu.Items.Add("Catalog folders...", null, delegate { EditFolders(); });
        menu.Items.Add("Rescan catalog", null, delegate { Scan(); });
        var shortcuts = new ToolStripMenuItem("Shortcut key");
        for (int i = 1; i < ShortcutNames.Length; i++)
        {
            int shortcut = i;
            shortcuts.DropDownItems.Add(ShortcutNames[i], null, delegate
            {
                if (SetHotkey(shortcut))
                {
                    settings.Shortcut = shortcut;
                    SaveSettings();
                }
                else MessageBox.Show(ShortcutNames[shortcut] + " is unavailable on this keyboard or already in use.", Text);
            });
        }
        shortcuts.DropDownOpening += delegate
        {
            for (int i = 1; i < ShortcutNames.Length; i++)
                ((ToolStripMenuItem)shortcuts.DropDownItems[i - 1]).Checked = hotkey == i;
        };
        menu.Items.Add(shortcuts);
        menu.Items.Add("Exit", null, delegate { exit = true; Close(); });
        tray.Icon = trayIcon;
        tray.Text = Text;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { OpenSearch(); };
        tray.Visible = true;
        refresh.Tick += delegate { Scan(); };
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        int preferred = settings.Shortcut != 0 ? settings.Shortcut : settings.UseCtrl ? 2 : 1;
        if (!SetHotkey(preferred) && !SetHotkey(1)) SetHotkey(2);
        refresh.Start();
        Scan();
        query.Focus();
    }

    bool SetHotkey(int id)
    {
        if (id < 1 || id >= ShortcutNames.Length) return false;
        if (hotkey == id) return true;
        uint key = 0x20;
        uint modifiers = id == 1 ? 1u : 2u;
        if (id == 3)
        {
            short mapped = VkKeyScan('\\');
            // A layout that requires AltGr cannot register a plain Win+backslash.
            if (mapped < 0 || (mapped >> 8) > 1) return false;
            key = (uint)(mapped & 0xff);
            modifiers = 8u | ((mapped & 0x100) != 0 ? 4u : 0u);
        }
        if (!RegisterHotKey(Handle, id, NoRepeat | modifiers, key)) return false;
        if (hotkey != 0) UnregisterHotKey(Handle, hotkey);
        hotkey = id;
        tray.Text = "QuickPick (" + ShortcutNames[id] + ")";
        UpdateStatus();
        return true;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam.ToInt32() == hotkey)
        {
            if (Visible && ContainsFocus) Hide();
            else OpenSearch();
        }
        base.WndProc(ref message);
    }

    void OpenSearch()
    {
        Show();
        Activate();
        query.Focus();
        query.SelectAll();
    }

    async void Scan()
    {
        int version = ++scanVersion;
        string[] folders = settings.Folders.ToArray();
        status.Text = "Scanning catalog...";
        var scanned = await Task.Run(() => Catalog.Scan(folders));
        if (IsDisposed || version != scanVersion) return;
        entries = scanned;
        ClearResultIcons();
        UpdateResults();
    }

    void DrawResult(object sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || e.Index >= results.Items.Count) return;
        var entry = (Entry)results.Items[e.Index];
        Bitmap bitmap;
        if (!resultIcons.TryGetValue(entry.Path, out bitmap))
        {
            resultIcons.Add(entry.Path, null);
            LoadResultIcon(entry.Path);
        }

        int size = Math.Min(SystemInformation.SmallIconSize.Height, e.Bounds.Height - 4);
        var iconBounds = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + (e.Bounds.Height - size) / 2, size, size);
        if (bitmap != null) e.Graphics.DrawImage(bitmap, iconBounds);
        else e.Graphics.DrawIcon(SystemIcons.Application, iconBounds);
        int textLeft = iconBounds.Right + 8;
        var textBounds = Rectangle.FromLTRB(textLeft, e.Bounds.Top, e.Bounds.Right - 4, e.Bounds.Bottom);
        TextRenderer.DrawText(e.Graphics, entry.Name, e.Font, textBounds, e.ForeColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    async void LoadResultIcon(string path)
    {
        int generation = iconGeneration;
        await iconReader.WaitAsync();
        try
        {
            if (generation != iconGeneration) return;
            var bitmap = await Task.Run(() => AppIcons.Read(path));
            if (generation != iconGeneration)
            {
                if (bitmap != null) bitmap.Dispose();
                return;
            }
            resultIcons[path] = bitmap;
            results.Invalidate();
        }
        finally { iconReader.Release(); }
    }

    void ClearResultIcons()
    {
        iconGeneration++;
        foreach (var bitmap in resultIcons.Values)
            if (bitmap != null) bitmap.Dispose();
        resultIcons.Clear();
    }

    void UpdateResults()
    {
        results.BeginUpdate();
        try
        {
            results.Items.Clear();
            if (query.Text.Trim().Length > 0)
                results.Items.AddRange(Catalog.Search(entries, query.Text.Trim(), settings.History).Take(100).ToArray());
            if (results.Items.Count > 0) results.SelectedIndex = 0;
        }
        finally { results.EndUpdate(); }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        var entry = results.SelectedItem as Entry;
        status.Text = entry != null ? entry.Path :
            query.Text.Trim().Length != 0 ? "No matches" :
            entries.Count + " catalog items  |  Down for recent launches" +
            (hotkey == 0 ? "  |  Shortcut unavailable" : "");
    }

    void HandleKeys(object sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Escape: Hide(); break;
            case Keys.Enter: LaunchSelected(); break;
            case Keys.Down:
                if (query.Text.Trim().Length == 0 && results.Items.Count == 0)
                {
                    results.Items.AddRange(Catalog.Search(entries, "", settings.History).Take(30).ToArray());
                    if (results.Items.Count > 0) results.SelectedIndex = 0;
                }
                else if (results.SelectedIndex + 1 < results.Items.Count) results.SelectedIndex++;
                break;
            case Keys.Up:
                if (results.SelectedIndex > 0) results.SelectedIndex--;
                break;
            default: return;
        }
        e.SuppressKeyPress = true;
    }

    void LaunchSelected()
    {
        var entry = results.SelectedItem as Entry;
        if (entry == null) return;
        try
        {
            using (Process.Start(new ProcessStartInfo
            {
                FileName = entry.Path.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase) ? "explorer.exe" : entry.Path,
                Arguments = entry.Path.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase) ? "\"" + entry.Path + "\"" : "",
                WorkingDirectory = Path.GetExtension(entry.Path).Equals(".exe", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetDirectoryName(entry.Path) : "",
                UseShellExecute = true
            })) { }
        }
        catch (Win32Exception error)
        {
            MessageBox.Show(this, error.Message, "Could not open " + entry.Name);
            return;
        }

        var usage = settings.History.FirstOrDefault(u => String.Equals(u.Path, entry.Path, StringComparison.OrdinalIgnoreCase));
        if (usage == null)
        {
            usage = new Usage { Path = entry.Path };
            settings.History.Add(usage);
        }
        usage.Count++;
        usage.LastUsed = DateTime.UtcNow;
        SaveSettings();
        query.Clear();
        UpdateResults();
        Hide();
    }

    void EditFolders()
    {
        using (var dialog = new Form { Text = "Catalog folders", ClientSize = new Size(520, 245),
            StartPosition = FormStartPosition.CenterScreen, MinimizeBox = false, MaximizeBox = false })
        {
            var list = new ListBox { Dock = DockStyle.Fill };
            list.Items.AddRange(settings.Folders.ToArray());
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40 };
            var add = new Button { Text = "Add folder..." , AutoSize = true };
            var remove = new Button { Text = "Remove", AutoSize = true };
            var done = new Button { Text = "Save", DialogResult = DialogResult.OK, AutoSize = true };
            add.Click += delegate
            {
                using (var entry = new Form { Text = "Add folder", ClientSize = new Size(520, 105),
                    StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                    MinimizeBox = false, MaximizeBox = false })
                {
                    var path = new TextBox { Left = 12, Top = 12, Width = 400 };
                    var browse = new Button { Text = "Browse...", Left = 420, Top = 10, Width = 88 };
                    var accept = new Button { Text = "Add", Left = 340, Top = 55, Width = 80 };
                    var cancel = new Button { Text = "Cancel", Left = 428, Top = 55, Width = 80, DialogResult = DialogResult.Cancel };
                    browse.Click += delegate
                    {
                        using (var picker = new FolderBrowserDialog { ShowNewFolderButton = false })
                        {
                            if (Directory.Exists(path.Text)) picker.SelectedPath = path.Text;
                            if (picker.ShowDialog(entry) == DialogResult.OK) path.Text = picker.SelectedPath;
                        }
                    };
                    accept.Click += delegate
                    {
                        string folder = Environment.ExpandEnvironmentVariables(path.Text.Trim().Trim('"'));
                        if (!Directory.Exists(folder))
                        {
                            MessageBox.Show(entry, "Enter an existing folder path.", "Add folder");
                            return;
                        }
                        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
                        if (folder.EndsWith(":")) folder += Path.DirectorySeparatorChar;
                        if (!list.Items.Cast<string>().Contains(folder, StringComparer.OrdinalIgnoreCase)) list.Items.Add(folder);
                        entry.DialogResult = DialogResult.OK;
                    };
                    entry.Controls.AddRange(new Control[] { path, browse, accept, cancel });
                    entry.AcceptButton = accept;
                    entry.CancelButton = cancel;
                    entry.ShowDialog(dialog);
                }
            };
            remove.Click += delegate { if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex); };
            buttons.Controls.AddRange(new Control[] { add, remove, done });
            dialog.Controls.Add(list);
            dialog.Controls.Add(buttons);
            dialog.AcceptButton = done;
            if (dialog.ShowDialog() != DialogResult.OK) return;
            settings.Folders = list.Items.Cast<string>().ToList();
            SaveSettings();
            Scan();
        }
    }

    Settings LoadSettings()
    {
        try
        {
            if (File.Exists(settingsPath))
                using (var stream = File.OpenRead(settingsPath)) return (Settings)serializer.Deserialize(stream);
        }
        catch (Exception error)
        {
            if (!(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)) throw;
            MessageBox.Show("QuickPick could not read its settings. " + error.Message, Text);
        }
        return new Settings();
    }

    void SaveSettings()
    {
        string temporary = settingsPath + ".tmp";
        try
        {
            using (var stream = File.Create(temporary)) serializer.Serialize(stream, settings);
            if (File.Exists(settingsPath)) File.Replace(temporary, settingsPath, null);
            else File.Move(temporary, settingsPath);
        }
        catch (Exception error)
        {
            if (!(error is IOException || error is UnauthorizedAccessException || error is InvalidOperationException)) throw;
            MessageBox.Show("QuickPick could not save settings beside the executable. " + error.Message, Text);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (hotkey != 0 && IsHandleCreated) UnregisterHotKey(Handle, hotkey);
            refresh.Dispose();
            tray.Dispose();
            trayIcon.Dispose();
            ClearResultIcons();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    static void Main()
    {
        bool firstInstance;
        using (var singleton = new Mutex(true, @"Local\QuickPickLauncher", out firstInstance))
        {
            if (!firstInstance)
            {
                MessageBox.Show("QuickPick is already running. Open it from the system tray.", "QuickPick");
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Launcher());
        }
    }
}



