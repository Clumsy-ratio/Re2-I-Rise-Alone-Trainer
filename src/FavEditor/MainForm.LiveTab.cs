using System.Globalization;
using System.Windows.Forms;
using MemEdit;

namespace Resp2FavEditor;

public sealed partial class MainForm
{
    private readonly BufferedDataGridView _liveGrid = new BufferedDataGridView();
    private readonly Button _btnLiveConnect = new Button();
    private readonly Button _btnLiveDisconnect = new Button();
    private readonly Button _btnLiveRefresh = new Button();
    private readonly Button _btnLiveApply = new Button();
    private readonly CheckBox _chkLiveAuto = new CheckBox();
    private readonly ComboBox _cboLiveGroup = new ComboBox();
    private readonly Label _lblLiveStatus = new Label();
    private readonly Label _lblLiveMatched = new Label();
    private readonly System.Windows.Forms.Timer _liveTimer = new System.Windows.Forms.Timer();
    private readonly Dictionary<string, string> _liveEntered = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<PropertySlot> _liveSlots = new List<PropertySlot>();

    private MemEdit.GameProcess _liveProc;
    private MemEdit.LiveSave _liveSave;
    private bool _liveScanning;
    private bool _liveGridLocked;
    private bool _liveGroupFilling;
    private DateTime _liveLastRefresh = DateTime.MinValue;
    private bool _liveDisconnecting;

    private const int LColName = 0;
    private const int LColKey = 1;
    private const int LColCurrent = 2;
    private const int LColNew = 3;
    private const int LColRange = 4;
    private const int LColStatus = 5;

    private bool LiveConnected => _liveSave != null;

    // ---------------- 实时页 UI ----------------

    private TabPage BuildLivePage()
    {
        var page = new TabPage("实时（游戏运行中）") { BackColor = SystemColors.Window, Padding = new Padding(6) };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 2)
        };

        InitButton(_btnLiveConnect, "连接游戏", LiveConnect_Click);
        _btnLiveConnect.Font = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);
        InitButton(_btnLiveDisconnect, "断开", LiveDisconnect_Click);
        InitButton(_btnLiveRefresh, "刷新当前值", LiveRefresh_Click);
        InitButton(_btnLiveApply, "应用改动", LiveApply_Click);

        _chkLiveAuto.Text = "自动刷新（1 秒）";
        _chkLiveAuto.AutoSize = true;
        _chkLiveAuto.Margin = new Padding(10, 8, 8, 4);
        _chkLiveAuto.CheckedChanged += LiveAuto_CheckedChanged;

        var lblGroup = MakeLabel("分组：");
        lblGroup.Margin = new Padding(3, 9, 2, 3);
        _cboLiveGroup.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboLiveGroup.Width = 130;
        _cboLiveGroup.Margin = new Padding(2, 6, 4, 4);
        _cboLiveGroup.SelectedIndexChanged += LiveGroup_Changed;

        bar.Controls.Add(_btnLiveConnect);
        bar.Controls.Add(_btnLiveDisconnect);
        bar.Controls.Add(_btnLiveRefresh);
        bar.Controls.Add(_btnLiveApply);
        bar.Controls.Add(_chkLiveAuto);
        bar.Controls.Add(lblGroup);
        bar.Controls.Add(_cboLiveGroup);

        _lblLiveStatus.AutoSize = true;
        _lblLiveStatus.ForeColor = DimColor;
        _lblLiveStatus.Margin = new Padding(3, 4, 3, 2);
        _lblLiveStatus.Text = "未连接。点“连接游戏”后会自动扫描内存（1~10 秒），期间界面不会卡。";

        _lblLiveMatched.AutoSize = true;
        _lblLiveMatched.ForeColor = DimColor;
        _lblLiveMatched.Margin = new Padding(3, 0, 3, 2);
        _lblLiveMatched.Text = "";

        var infoPanel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
        infoPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        infoPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        infoPanel.Controls.Add(_lblLiveStatus, 0, 0);
        infoPanel.Controls.Add(_lblLiveMatched, 0, 1);

        ConfigGrid(_liveGrid);
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lName", HeaderText = "属性名", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 120, FillWeight = 40, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lKey", HeaderText = "键名", Width = 190, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lCur", HeaderText = "当前值（内存）", Width = 120, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lNew", HeaderText = "新值（可填）", Width = 110,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lRange", HeaderText = "范围", Width = 130, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _liveGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "lStatus", HeaderText = "状态", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 150, FillWeight = 45, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });

        _liveGrid.CellValueChanged += LiveGrid_CellValueChanged;
        _liveGrid.CellEndEdit += LiveGrid_CellEndEdit;
        _liveGrid.DataError += Grid_DataError;

        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(infoPanel, 0, 1);
        layout.Controls.Add(_liveGrid, 0, 2);
        page.Controls.Add(layout);

        _liveTimer.Interval = 1000;
        _liveTimer.Tick += LiveTimer_Tick;
        _liveTimer.Start();

        var tip = new ToolTip();
        tip.SetToolTip(_btnLiveConnect, "先启动游戏并读档进游戏，再连接；扫描需要 1~10 秒");
        tip.SetToolTip(_btnLiveApply, "逐个写内存并回读复核；失败的行会标红");
        tip.SetToolTip(_chkLiveAuto, "每秒只读刷新当前值，不影响游戏");

        UpdateLiveUi();
        return page;
    }

    private void UpdateLiveUi()
    {
        bool connected = _liveSave != null;
        _btnLiveConnect.Enabled = !_liveScanning && !connected;
        _btnLiveDisconnect.Enabled = connected || _liveScanning;
        _btnLiveRefresh.Enabled = connected && !_liveScanning;
        _btnLiveApply.Enabled = connected && !_liveScanning;
        _chkLiveAuto.Enabled = connected;
        _cboLiveGroup.Enabled = connected;
        _liveGrid.Enabled = connected && !_liveScanning;
    }

    private void SetLiveStatus(string text, Color color)
    {
        _lblLiveStatus.Text = text;
        _lblLiveStatus.ForeColor = color;
    }

    private void LiveConnect_Click(object sender, EventArgs e)
    {
        if (_liveScanning) return;
        if (_liveSave != null)
        {
            Info("已经连接了游戏，先点“断开”再重连。");
            return;
        }

        if (!MemEdit.GameProcess.IsRunning())
        {
            SetLiveStatus("游戏没有运行（进程名：重生2我独自逆袭）。请先启动游戏并读档进游戏。", WarnColor);
            MessageBox.Show(this, "没有检测到游戏进程。" + Environment.NewLine + Environment.NewLine
                + "请先启动游戏，并读档进入游戏（进到能看到属性/状态的地方）后再连接。",
                "游戏未运行", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            _liveProc = MemEdit.GameProcess.Attach();
        }
        catch (Exception ex)
        {
            AppLog.Error("连接游戏进程失败", ex);
            SetLiveStatus("连接失败：" + ex.Message, WarnColor);
            MessageBox.Show(this, ErrorText.For(ex, "连接游戏进程"), "连接失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        AppLog.Info("已连接游戏进程 pid=" + _liveProc.Pid + "，开始后台扫描内存");
        _liveScanning = true;
        UpdateLiveUi();
        SetLiveStatus("正在扫描内存…（首次约 1~10 秒，界面不会卡）", WarnColor);
        _lblLiveMatched.Text = "";

        var proc = _liveProc;
        Task.Run(delegate
        {
            try
            {
                var fingerprint = BuildLiveFingerprint();
                var save = MemEdit.LiveSave.Discover(proc,
                    delegate (string s) { AppLog.Info("实时扫描：" + s); },
                    fingerprint);
                return new object[] { save, null };
            }
            catch (Exception ex)
            {
                return new object[] { null, ex };
            }
        }).ContinueWith(delegate (Task<object[]> t)
        {
            object[] r;
            try { r = t.Result; } catch (Exception ex) { r = new object[] { null, ex }; }
            try { BeginInvoke(new Action(delegate { OnLiveDiscovered(r); })); } catch { }
        });
    }

    private void OnLiveDiscovered(object[] result)
    {
        _liveScanning = false;
        if (IsDisposed) return;

        var save = result != null && result.Length > 0 ? result[0] as MemEdit.LiveSave : null;
        var err = result != null && result.Length > 1 ? result[1] as Exception : null;

        if (save == null)
        {
            AppLog.Error("实时扫描内存失败", err);
            SetLiveStatus("扫描失败：" + (err == null ? "未知原因" : err.Message), WarnColor);
            UpdateLiveUi();

            var msg = new List<string>();
            msg.Add(err == null ? "扫描失败：未知原因。" : ("扫描内存失败：" + err.Message));
            msg.Add("");
            msg.Add("可能原因：");
            msg.Add("· 游戏还没读档进入（请进到游戏内再连接）");
            msg.Add("· 游戏版本/结构与工具预期不同");
            msg.Add("· 没有权限读取游戏内存（试试以管理员身份运行本工具）");
            msg.Add("");
            msg.Add("详细信息见日志：" + AppLog.LogFile);
            msg.Add("");
            msg.Add("诊断命令（把输出发给开发者即可）：");
            msg.Add("  src\\MemCli\\bin\\Release\\net8.0\\Resp2MemCli.exe list");

            MessageBox.Show(this, string.Join(Environment.NewLine, msg.ToArray()), "扫描失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DisconnectLive("扫描失败");
            return;
        }

        _liveSave = save;
        _lblLiveMatched.Text = "定位信息：" + (string.IsNullOrEmpty(save.MatchedBy) ? "(无)" : save.MatchedBy)
                               + "  ·  共读到 " + CountLiveKeys() + " 个 property_* 键";
        RebuildLiveGrid(false);
        RefreshLiveValues();
        UpdateLiveUi();
        AppLog.Info("实时连接成功：" + save.MatchedBy);
    }

    /// <summary>用“属性页读到的当前槽数值”做指纹，帮 Discover 挑对字典（没读存档时返回 null）。</summary>
    private IReadOnlyDictionary<string, int> BuildLiveFingerprint()
    {
        if (_session == null) return null;
        try
        {
            var root = SaveSession.GetSlotRoot(_session.Doc, _session.SlotKey);
            var map = SaveSession.ReadNumericData(root);
            if (map.Count == 0) return null;
            AppLog.Info("实时扫描指纹：" + map.Count + " 个键（来自已载入的存档槽）");
            return map;
        }
        catch (Exception ex)
        {
            AppLog.Warn("构建实时指纹失败（继续不传指纹）：" + ex.Message);
            return null;
        }
    }

    private int CountLiveKeys()
    {
        if (_liveSave == null) return 0;
        int n = 0;
        foreach (var k in _liveSave.Keys) n++;
        return n;
    }

    private void DisconnectLive(string reason)
    {
        if (_liveDisconnecting) return;
        _liveDisconnecting = true;
        try
        {
            try { if (_liveProc != null) _liveProc.Dispose(); } catch { }
            _liveProc = null;
            _liveSave = null;
            _liveSlots.Clear();
            _liveEntered.Clear();
            _liveScanning = false;
            try { _liveGrid.Rows.Clear(); } catch { }
            SetLiveStatus(string.IsNullOrEmpty(reason) ? "未连接。" : ("已断开：" + reason), DimColor);
            _lblLiveMatched.Text = "";
            UpdateLiveUi();
        }
        finally
        {
            _liveDisconnecting = false;
        }
    }

    private void LiveDisconnect_Click(object sender, EventArgs e)
    {
        DisconnectLive("手动断开");
        AppLog.Info("实时连接已手动断开");
    }

    private void RebuildLiveGrid(bool preserve)
    {
        if (preserve)
        {
            foreach (DataGridViewRow row in _liveGrid.Rows)
            {
                var s = row.Tag as PropertySlot;
                if (s == null) continue;
                _liveEntered[s.FullKey] = Convert.ToString(row.Cells[LColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }
        else
        {
            _liveEntered.Clear();
        }

        _liveSlots.Clear();
        if (_liveSave != null)
        {
            foreach (var fullKey in _liveSave.Keys)
            {
                if (string.IsNullOrEmpty(fullKey)) continue;
                if (!fullKey.StartsWith(PropertyCatalog.DataPrefix, StringComparison.Ordinal)) continue;
                if (PropertyCatalog.IsFavorabilityKey(fullKey)) continue;
                string key = PropertyCatalog.KeyFromFullKey(fullKey);
                var info = PropertyCatalog.Find(key);
                _liveSlots.Add(new PropertySlot
                {
                    FullKey = fullKey,
                    Key = key,
                    Name = info == null ? null : info.Name,
                    Group = info == null ? "未收录" : info.Group,
                    Min = info == null ? null : info.Min,
                    Max = info == null ? null : info.Max,
                    Note = info == null ? null : info.Note,
                    Current = _liveSave.GetValue(fullKey)
                });
            }
            PropertySlot.Sort(_liveSlots);
        }

        RefreshLiveGroupChoices();
        string filter = _cboLiveGroup.SelectedItem as string;

        _liveGridLocked = true;
        try
        {
            _liveGrid.Rows.Clear();
            foreach (var s in _liveSlots)
            {
                if (!string.IsNullOrEmpty(filter) && filter != "全部" && !string.Equals(s.Group ?? "其它", filter, StringComparison.Ordinal)) continue;
                int idx = _liveGrid.Rows.Add();
                var row = _liveGrid.Rows[idx];
                row.Tag = s;
                row.Cells[LColName].Value = s.DisplayName;
                row.Cells[LColKey].Value = s.Key;
                row.Cells[LColCurrent].Value = s.CurrentText;
                row.Cells[LColRange].Value = s.RangeText;
                string kept;
                row.Cells[LColNew].Value = _liveEntered.TryGetValue(s.FullKey, out kept) ? kept : s.CurrentText;
            }
            _liveGrid.ClearSelection();
        }
        finally
        {
            _liveGridLocked = false;
        }

        UpdateAllLiveRowStates();
        UpdateLiveUi();
    }

    private void RefreshLiveGroupChoices()
    {
        var groups = new List<string>();
        groups.Add("全部");
        foreach (var p in PropertyCatalog.All)
        {
            string g = string.IsNullOrWhiteSpace(p.Group) ? "其它" : p.Group;
            if (!groups.Contains(g)) groups.Add(g);
        }
        foreach (var s in _liveSlots)
        {
            string g = string.IsNullOrWhiteSpace(s.Group) ? "其它" : s.Group;
            if (!groups.Contains(g)) groups.Add(g);
        }

        string current = _cboLiveGroup.SelectedItem as string;
        if (string.IsNullOrEmpty(current) || !groups.Contains(current)) current = "全部";

        _liveGroupFilling = true;
        try
        {
            _cboLiveGroup.Items.Clear();
            foreach (var g in groups) _cboLiveGroup.Items.Add(g);
            _cboLiveGroup.SelectedItem = current;
        }
        finally
        {
            _liveGroupFilling = false;
        }
    }

    private void LiveGroup_Changed(object sender, EventArgs e)
    {
        if (_liveGroupFilling || _liveSave == null) return;
        RebuildLiveGrid(true);
    }

    private void UpdateLiveRowState(DataGridViewRow row)
    {
        if (row == null) return;
        var slot = row.Tag as PropertySlot;
        if (slot == null) return;

        string text = Convert.ToString(row.Cells[LColNew].Value, CultureInfo.InvariantCulture);
        text = text == null ? string.Empty : text.Trim();

        string status;
        Color color = DimColor;
        bool valid = true;

        if (text.Length == 0) status = "未修改";
        else
        {
            int v;
            if (!FavValue.TryParse(text, out v)) { status = "格式错误：需要整数"; color = WarnColor; valid = false; }
            else if (!slot.RangeOk(v)) { status = "超出范围（" + slot.RangeText + "）"; color = WarnColor; valid = false; }
            else if (slot.Current.HasValue && slot.Current.Value == v) status = "未修改";
            else { status = "待写入：" + slot.CurrentText + " → " + v.ToString(CultureInfo.InvariantCulture); color = OkColor; }
        }

        row.Cells[LColStatus].Value = status;
        row.Cells[LColStatus].Style.ForeColor = color;
        row.Cells[LColNew].Style.ForeColor = valid ? SystemColors.WindowText : WarnColor;
    }

    private void UpdateAllLiveRowStates()
    {
        foreach (DataGridViewRow row in _liveGrid.Rows) UpdateLiveRowState(row);
    }

    private void LiveGrid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
    {
        if (_liveGridLocked || e.RowIndex < 0) return;
        var row = _liveGrid.Rows[e.RowIndex];
        var slot = row.Tag as PropertySlot;
        if (e.ColumnIndex == LColNew)
        {
            if (slot != null) _liveEntered[slot.FullKey] = Convert.ToString(row.Cells[LColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            UpdateLiveRowState(row);
        }
    }

    private void LiveGrid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
    {
        if (_liveGridLocked || e.RowIndex < 0) return;
        if (e.ColumnIndex == LColNew) UpdateLiveRowState(_liveGrid.Rows[e.RowIndex]);
    }

    private void RefreshLiveValues()
    {
        if (_liveSave == null) return;

        int read = 0, miss = 0;
        _liveGridLocked = true;
        try
        {
            foreach (DataGridViewRow row in _liveGrid.Rows)
            {
                var slot = row.Tag as PropertySlot;
                if (slot == null) continue;
                var v = _liveSave.GetValue(slot.FullKey);
                slot.Current = v;
                row.Cells[LColCurrent].Value = slot.CurrentText;
                if (v.HasValue) read++; else miss++;
                UpdateLiveRowState(row);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("实时刷新读取失败：" + ex.Message);
        }
        finally
        {
            _liveGridLocked = false;
        }

        _liveLastRefresh = DateTime.Now;
        SetLiveStatus("已连接 pid=" + (_liveProc == null ? "?" : _liveProc.Pid.ToString(CultureInfo.InvariantCulture))
                      + "  ·  最后刷新 " + _liveLastRefresh.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                      + "  ·  可读 " + read + " 项" + (miss > 0 ? ("，读失败 " + miss + " 项") : string.Empty)
                      + "  ·  实时模式不碰存档文件", miss == 0 ? OkColor : WarnColor);

        if (read == 0 && miss > 0)
        {
            AppLog.Warn("实时读取全部失败，判定为已断连");
            DisconnectLive("读不到内存数据（游戏可能已退出或回到标题画面）");
        }
    }

    private void LiveRefresh_Click(object sender, EventArgs e)
    {
        if (_liveSave == null) return;
        RefreshLiveValues();
        SetFooter("实时值已刷新（" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "）");
    }

    private void LiveAuto_CheckedChanged(object sender, EventArgs e)
    {
        AppLog.Info("实时自动刷新：" + (_chkLiveAuto.Checked ? "开" : "关"));
        if (_chkLiveAuto.Checked && _liveSave != null) RefreshLiveValues();
    }

    private void LiveTimer_Tick(object sender, EventArgs e)
    {
        if (!_chkLiveAuto.Checked || _liveSave == null || _liveScanning) return;
        try
        {
            if (!MemEdit.GameProcess.IsRunning())
            {
                AppLog.Warn("实时定时器发现游戏进程消失");
                DisconnectLive("游戏已退出");
                return;
            }
            RefreshLiveValues();
        }
        catch (Exception ex)
        {
            AppLog.Warn("实时自动刷新异常：" + ex.Message);
            DisconnectLive("刷新异常：" + ex.Message);
        }
    }

    private void LiveApply_Click(object sender, EventArgs e)
    {
        if (_liveSave == null)
        {
            Info("请先连接游戏。");
            return;
        }

        var todo = new List<PropertySlot>();
        var wants = new List<int>();
        var problems = new List<string>();

        foreach (DataGridViewRow row in _liveGrid.Rows)
        {
            var slot = row.Tag as PropertySlot;
            if (slot == null) continue;
            string text = Convert.ToString(row.Cells[LColNew].Value, CultureInfo.InvariantCulture);
            text = text == null ? string.Empty : text.Trim();
            if (text.Length == 0) continue;
            int v;
            if (!FavValue.TryParse(text, out v)) { problems.Add(slot.DisplayName + "：[" + text + "] 不是整数"); continue; }
            if (!slot.RangeOk(v)) { problems.Add(slot.DisplayName + "：" + v + " 超出范围 " + slot.RangeText); continue; }
            if (slot.Current.HasValue && slot.Current.Value == v) continue;
            todo.Add(slot);
            wants.Add(v);
        }

        if (problems.Count > 0)
        {
            var lines = new List<string>();
            lines.Add("有 " + problems.Count + " 处输入不合法，请先修正：");
            lines.Add("");
            for (int i = 0; i < Math.Min(10, problems.Count); i++) lines.Add("· " + problems[i]);
            MessageBox.Show(this, string.Join(Environment.NewLine, lines.ToArray()), "无法写入", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (todo.Count == 0)
        {
            Info("没有需要写入的改动。");
            return;
        }

        if (!MemEdit.GameProcess.IsRunning())
        {
            MessageBox.Show(this, "游戏进程已经消失，无法写入。", "游戏已退出", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DisconnectLive("游戏已退出");
            return;
        }

        var confirm = new List<string>();
        confirm.Add("确认把下列 " + todo.Count + " 处属性直接写进游戏内存？");
        confirm.Add("");
        confirm.Add("【注意】这是内存修改，不写存档文件：游戏内会立刻生效，");
        confirm.Add("但只有你在游戏内正常存档后，改动才会留在存档里。");
        confirm.Add("");
        foreach (var l in BuildLivePreview(todo, wants)) confirm.Add(l);

        var answer = MessageBox.Show(this, string.Join(Environment.NewLine, confirm.ToArray()),
            "二次确认：写内存", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            SetFooter("已取消写内存。");
            return;
        }

        int ok = 0;
        var failed = new List<string>();
        var marks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < todo.Count; i++)
        {
            var slot = todo[i];
            int want = wants[i];
            bool set = false;
            string why = "";
            try
            {
                set = _liveSave.SetValue(slot.FullKey, want);
                if (!set) why = "SetValue 返回 false";
            }
            catch (Exception ex)
            {
                why = ex.GetType().Name + ": " + ex.Message;
            }

            if (set)
            {
                var back = _liveSave.GetValue(slot.FullKey);
                if (back.HasValue && back.Value == want)
                {
                    ok++;
                    marks[slot.FullKey] = "已写入 ✔";
                    AppLog.Info("实时写入成功：" + slot.FullKey + " " + slot.CurrentText + " → " + want);
                }
                else
                {
                    why = "回读复核不一致（期望 " + want + "，实际 " + (back.HasValue ? back.Value.ToString(CultureInfo.InvariantCulture) : "null") + "）";
                    marks[slot.FullKey] = "写入后复核失败";
                    failed.Add(slot.DisplayName + "：" + why);
                    AppLog.Warn("实时写入复核失败：" + slot.FullKey + " " + why);
                }
            }
            else
            {
                marks[slot.FullKey] = "写入失败";
                failed.Add(slot.DisplayName + "：" + why);
                AppLog.Warn("实时写入失败：" + slot.FullKey + " " + why);
            }
        }

        RefreshLiveValues();
        _liveGridLocked = true;
        try
        {
            foreach (DataGridViewRow row in _liveGrid.Rows)
            {
                var slot = row.Tag as PropertySlot;
                if (slot == null) continue;
                string mark;
                if (!marks.TryGetValue(slot.FullKey, out mark)) continue;
                row.Cells[LColStatus].Value = mark;
                row.Cells[LColStatus].Style.ForeColor = mark.StartsWith("已写入", StringComparison.Ordinal) ? OkColor : WarnColor;
            }
        }
        finally
        {
            _liveGridLocked = false;
        }

        _liveEntered.Clear();

        var done = new List<string>();
        done.Add("写入完成：成功 " + ok + " 处，失败 " + failed.Count + " 处。");
        if (failed.Count > 0)
        {
            done.Add("");
            done.Add("失败明细（前 10 条）：");
            for (int i = 0; i < Math.Min(10, failed.Count); i++) done.Add("· " + failed[i]);
        }
        done.Add("");
        done.Add("提示：内存修改不落盘；想让修改留在存档里，请在游戏内正常存档一次。");

        MessageBox.Show(this, string.Join(Environment.NewLine, done.ToArray()),
            ok > 0 && failed.Count == 0 ? "写入成功" : "写入完成（有失败）",
            MessageBoxButtons.OK, ok > 0 && failed.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);

        SetFooter("实时写入：成功 " + ok + "，失败 " + failed.Count);
    }

    private List<string> BuildLivePreview(List<PropertySlot> todo, List<int> wants)
    {
        var lines = new List<string>();
        for (int i = 0; i < todo.Count; i++)
        {
            if (i >= 12) { lines.Add("…（其余 " + (todo.Count - 12) + " 处略）"); break; }
            lines.Add("· " + todo[i].DisplayName + "：" + todo[i].CurrentText + " → " + wants[i].ToString(CultureInfo.InvariantCulture));
        }
        return lines;
    }
}
