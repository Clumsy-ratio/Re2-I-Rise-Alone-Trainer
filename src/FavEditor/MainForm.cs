using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using SaveCodec;

namespace Resp2FavEditor;

public sealed partial class MainForm : Form
{
    private const string AppTitle = "重生2：我独自逆袭 — 好感度修改器";

    private static readonly Color OkColor = Color.FromArgb(0, 120, 60);
    private static readonly Color WarnColor = Color.FromArgb(190, 30, 30);
    private static readonly Color DimColor = Color.FromArgb(92, 92, 92);
    private static readonly Color NewKeyColor = Color.FromArgb(0, 96, 160);

    // 列索引
    private const int ColCheck = 0;
    private const int ColCode = 1;
    private const int ColName = 2;
    private const int ColCurrent = 3;
    private const int ColNew = 4;
    private const int ColStatus = 5;

    private readonly TextBox _txtPath = new TextBox();
    private readonly Button _btnBrowse = new Button();
    private readonly Button _btnReload = new Button();
    private readonly Button _btnReloadNames = new Button();
    private readonly ComboBox _cboSlot = new ComboBox();
    private readonly Label _lblGame = new Label();
    private readonly Label _lblCatalog = new Label();
    private readonly Label _lblFooter = new Label();
    private readonly TabControl _tabs = new TabControl();
    private readonly BufferedDataGridView _grid = new BufferedDataGridView();
    private readonly NumericUpDown _numBatch = new NumericUpDown();
    private readonly Button _btnSave = new Button();
    private readonly Button _btnRestore = new Button();
    private readonly Button _btnExport = new Button();
    private readonly Button _btnViewLog = new Button();
    private readonly Button _btnOpenLogDir = new Button();
    private readonly Button _btnBatchChecked = new Button();
    private readonly Button _btnBatchAll = new Button();
    private readonly Button _btnResetNew = new Button();
    private readonly Button _btnCheckAll = new Button();
    private readonly Button _btnUncheckAll = new Button();
    private readonly CheckBox _chkShowLegacy = new CheckBox();
    private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();

    private SaveSession _session;
    /// <summary>用户填过的「新好感度」（按代号缓存，重建表格/切换旧键别名显示时不丢）。</summary>
    private readonly Dictionary<string, string> _enteredValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>用户勾选过的代号。</summary>
    private readonly HashSet<string> _checkedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private bool _busy;
    private bool _suppressSlotEvent;
    private bool _gridLocked;
    private bool _lastGameRunning;

    public MainForm(string initialPath)
    {
        Text = AppTitle;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1000, 620);
        Size = new Size(1160, 760);

        BuildUi();

        _timer.Interval = 1500;
        _timer.Tick += Timer_Tick;
        _timer.Start();

        Load += delegate { OnFormLoad(initialPath); };
        FormClosing += Form_FormClosing;
    }

    // ---------------- 界面构建 ----------------

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10, 8, 10, 8)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        root.Controls.Add(BuildTopPanel(), 0, 0);
        root.Controls.Add(BuildMainTabs(), 0, 1);
        root.Controls.Add(BuildActionPanel(), 0, 2);
        root.Controls.Add(BuildFooter(), 0, 3);

        Controls.Add(root);
    }

    /// <summary>三个页签：好感度 / 属性（存档）/ 实时（内存）。</summary>
    private Control BuildMainTabs()
    {
        _tabs.Dock = DockStyle.Fill;
        _tabs.Margin = new Padding(0, 2, 0, 2);

        var favPage = new TabPage("好感度（存档）") { BackColor = SystemColors.Window, Padding = new Padding(6) };
        var favLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        favLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        favLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        favLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        favLayout.Controls.Add(BuildFavToolbar(), 0, 0);
        favLayout.Controls.Add(BuildGridArea(), 0, 1);
        favPage.Controls.Add(favLayout);

        _tabs.TabPages.Add(favPage);
        _tabs.TabPages.Add(BuildPropertyPage());
        _tabs.TabPages.Add(BuildLivePage());
        return _tabs;
    }

    /// <summary>好感度页的工具条（批量、勾选、旧键别名开关）。</summary>
    private Control BuildFavToolbar()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 2)
        };

        var lblBatch = MakeLabel("批量设为：");
        lblBatch.Margin = new Padding(3, 9, 2, 3);

        _numBatch.Minimum = FavValue.Min;
        _numBatch.Maximum = FavValue.Max;
        _numBatch.Value = 100;
        _numBatch.Width = 76;
        _numBatch.Margin = new Padding(2, 6, 6, 4);

        InitButton(_btnBatchChecked, "应用到勾选行", BatchChecked_Click);
        InitButton(_btnBatchAll, "应用到全部行", BatchAll_Click);
        InitButton(_btnResetNew, "重置新值为当前值", ResetNew_Click);
        InitButton(_btnCheckAll, "全选", CheckAll_Click);
        InitButton(_btnUncheckAll, "全不选", UncheckAll_Click);

        _chkShowLegacy.Text = "显示旧键别名（不建议改）";
        _chkShowLegacy.AutoSize = true;
        _chkShowLegacy.Margin = new Padding(10, 8, 3, 4);
        _chkShowLegacy.CheckedChanged += ShowLegacy_CheckedChanged;

        bar.Controls.Add(lblBatch);
        bar.Controls.Add(_numBatch);
        bar.Controls.Add(_btnBatchChecked);
        bar.Controls.Add(_btnBatchAll);
        bar.Controls.Add(_btnResetNew);
        bar.Controls.Add(_btnCheckAll);
        bar.Controls.Add(_btnUncheckAll);
        bar.Controls.Add(_chkShowLegacy);

        var t = new ToolTip();
        t.SetToolTip(_numBatch, "允许范围 " + FavValue.RangeText);
        t.SetToolTip(_btnBatchChecked, "只填充打了勾的行");
        t.SetToolTip(_btnBatchAll, "填充所有角色行（无记录的角色会新增键）");
        t.SetToolTip(_chkShowLegacy, "legacy-alias 是旧键别名，游戏读档会自动并到新键；两个都改容易自相矛盾，所以默认隐藏");
        return bar;
    }

    private Control BuildTopPanel()
    {
        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 6,
            RowCount = 3,
            Margin = new Padding(0, 0, 0, 6)
        };
        top.ColumnStyles.Clear();
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 3; i++) top.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtPath.Dock = DockStyle.Fill;
        _txtPath.Margin = new Padding(3, 5, 3, 5);
        _txtPath.Font = new Font(Font.FontFamily, Font.Size);

        InitButton(_btnBrowse, "浏览…", Browse_Click);
        InitButton(_btnReload, "重新读取", Reload_Click);
        InitButton(_btnReloadNames, "重新加载角色名", ReloadNames_Click);

        _cboSlot.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboSlot.Dock = DockStyle.Fill;
        _cboSlot.Margin = new Padding(3, 5, 3, 5);
        _cboSlot.SelectedIndexChanged += Slot_SelectedIndexChanged;

        _lblGame.AutoSize = true;
        _lblGame.Margin = new Padding(3, 8, 3, 4);
        _lblGame.ForeColor = DimColor;
        _lblGame.Text = "检测中…";

        _lblCatalog.AutoSize = true;
        _lblCatalog.Margin = new Padding(3, 4, 3, 2);
        _lblCatalog.ForeColor = DimColor;
        _lblCatalog.Text = "角色名来源：检测中…";

        top.Controls.Add(MakeLabel("存档路径："), 0, 0);
        top.Controls.Add(_txtPath, 1, 0);
        top.Controls.Add(_btnBrowse, 2, 0);
        top.Controls.Add(_btnReload, 3, 0);
        top.Controls.Add(_btnReloadNames, 4, 0);

        top.Controls.Add(MakeLabel("存档槽："), 0, 1);
        top.Controls.Add(_cboSlot, 1, 1);
        top.SetColumnSpan(_cboSlot, 2);
        top.Controls.Add(_lblGame, 3, 1);
        top.SetColumnSpan(_lblGame, 3);

        top.Controls.Add(MakeLabel("角色名："), 0, 2);
        top.Controls.Add(_lblCatalog, 1, 2);
        top.SetColumnSpan(_lblCatalog, 5);

        var tip = new ToolTip();
        tip.SetToolTip(_btnReloadNames, "重新读取 data/characters.json（角色中文名表）");
        tip.SetToolTip(_btnReload, "重新从磁盘解密读取存档");
        tip.SetToolTip(_cboSlot, "存档里有多个槽（自动存档/手动存档），改错槽等于改错档");
        tip.SetToolTip(_txtPath, "SaveData.dat 的路径（可手工粘贴）");
        return top;
    }

    private Control BuildGridArea()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.Margin = new Padding(0, 2, 0, 2);
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = true;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;
        _grid.AutoGenerateColumns = false;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);

        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "colCheck", HeaderText = "勾选", Width = 46,
            Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colCode", HeaderText = "代号", Width = 88, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colName", HeaderText = "角色名",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120, FillWeight = 40,
            ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colCurrent", HeaderText = "当前好感度", Width = 104, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colNew", HeaderText = "新好感度（可填）", Width = 128,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "colStatus", HeaderText = "状态",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 170, FillWeight = 60,
            ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });

        _grid.CellValueChanged += Grid_CellValueChanged;
        _grid.CellEndEdit += Grid_CellEndEdit;
        _grid.CurrentCellDirtyStateChanged += Grid_CurrentCellDirtyStateChanged;
        _grid.DataError += Grid_DataError;
        return _grid;
    }

    private Control BuildActionPanel()
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 6, 0, 2)
        };

        InitButton(_btnSave, "保存到存档", Save_Click);
        _btnSave.Font = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);
        _btnSave.BackColor = Color.FromArgb(0, 122, 204);
        _btnSave.ForeColor = Color.White;
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.Padding = new Padding(8, 2, 8, 2);

        InitButton(_btnRestore, "还原上一份备份", Restore_Click);
        InitButton(_btnExport, "导出明文 JSON…", Export_Click);

        var sep1 = MakeLabel("");
        sep1.AutoSize = false;
        sep1.Width = 14;

        InitButton(_btnViewLog, "查看日志", ViewLog_Click);
        InitButton(_btnOpenLogDir, "打开日志目录", OpenLogDir_Click);

        panel.Controls.Add(_btnSave);
        panel.Controls.Add(_btnRestore);
        panel.Controls.Add(_btnExport);
        panel.Controls.Add(sep1);
        panel.Controls.Add(_btnViewLog);
        panel.Controls.Add(_btnOpenLogDir);

        var t = new ToolTip();
        t.SetToolTip(_btnSave, "先自动备份，再做白名单校验（只允许改好感度键与 properties.json 里的属性键）；游戏运行期间禁用");
        t.SetToolTip(_btnRestore, "用存档同级 FavEditorBackup 目录里最近一份备份覆盖存档");
        return panel;
    }

    private Control BuildFooter()
    {
        _lblFooter.Dock = DockStyle.Fill;
        _lblFooter.AutoSize = false;
        _lblFooter.Height = 36;
        _lblFooter.TextAlign = ContentAlignment.MiddleLeft;
        _lblFooter.ForeColor = DimColor;
        _lblFooter.Text = "就绪。日志：" + AppLog.LogFile;
        return _lblFooter;
    }

    private Label MakeLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 8, 4, 4) };
    }

    private static void InitButton(Button b, string text, EventHandler handler)
    {
        b.Text = text;
        b.AutoSize = true;
        b.Margin = new Padding(3, 5, 3, 5);
        b.Padding = new Padding(4, 1, 4, 1);
        b.Click += handler;
    }

    // ---------------- 生命周期 ----------------

    private void OnFormLoad(string initialPath)
    {
        AppLog.Info("主窗口已打开，标题：" + AppTitle);
        try { CharacterCatalog.Reload(true); } catch (Exception ex) { AppLog.Warn("角色表加载失败：" + ex.Message); }
        try { PropertyCatalog.Reload(true); } catch (Exception ex) { AppLog.Warn("属性表加载失败：" + ex.Message); }
        UpdateCatalogLabel();
        if (_session == null) RebuildPropertyGrid(false);
        RefreshGameState();

        string path = initialPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            try { path = SaveFileCodec.DefaultSavePath; } catch { path = null; }
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            _txtPath.Text = path;
            if (File.Exists(path))
            {
                BeginLoad(path, null, silent: true);
            }
            else
            {
                SetFooter("未找到存档：" + path + " —— 可以点“浏览…”选择 SaveData.dat 所在文件");
                AppLog.Warn("默认存档不存在：" + path);
            }
        }
        else
        {
            SetFooter("请点“浏览…”选择 SaveData.dat");
        }
    }

    private void Form_FormClosing(object sender, FormClosingEventArgs e)
    {
        try
        {
            int pending = CountPendingChanges() + CountPendingPropertyChanges();
            if (pending > 0)
            {
                var r = MessageBox.Show(this,
                    "还有 " + pending + " 处修改没有写入存档，确定退出？",
                    "确认退出", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            AppLog.Info("窗口关闭，待写入改动 " + pending + " 处");
        }
        catch (Exception ex)
        {
            AppLog.Warn("关闭窗口时的检查出错：" + ex.Message);
        }

        try { DisconnectLive("窗口关闭"); } catch { }
        try { _liveTimer.Stop(); } catch { }
    }

    // ---------------- 载入/绑定 ----------------

    private bool BeginLoad(string path, string slotKey, bool silent)
    {
        if (_busy) return false;
        _busy = true;
        Cursor = Cursors.WaitCursor;
        try
        {
            var s = SaveSession.Load(path, slotKey);
            BindSession(s);
            int present = 0;
            foreach (var slot in s.FavSlots) if (slot.ExistsInSave) present++;
            AppLog.Info("载入存档成功：" + s.DatPath + "；槽 " + s.SlotKey + "（" + s.SlotDisplayName + "）；槽总数 " + s.Slots.Count + "；好感度记录 " + present + " 个");
            return true;
        }
        catch (Exception ex)
        {
            _session = null;
            _grid.Rows.Clear();
            AppLog.Error("载入存档失败：" + path, ex);
            string msg = ErrorText.For(ex, "载入存档");
            SetFooter(msg.Replace(Environment.NewLine, " "));
            if (!silent)
                MessageBox.Show(this, msg, "载入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        finally
        {
            _busy = false;
            Cursor = Cursors.Default;
            RefreshGameState();
        }
    }

    private void BindSession(SaveSession s)
    {
        _session = s;
        _txtPath.Text = s.DatPath;

        _suppressSlotEvent = true;
        try
        {
            _cboSlot.Items.Clear();
            int sel = 0;
            for (int i = 0; i < s.Slots.Count; i++)
            {
                _cboSlot.Items.Add(s.Slots[i]);
                if (string.Equals(s.Slots[i].Key, s.SlotKey, StringComparison.OrdinalIgnoreCase)) sel = i;
            }
            if (_cboSlot.Items.Count > 0) _cboSlot.SelectedIndex = sel;
        }
        finally
        {
            _suppressSlotEvent = false;
        }

        RebuildGrid(false);
        RebuildPropertyGrid(false);
        UpdateCatalogLabel();

        var sb = new StringBuilder();
        sb.Append("已载入 ").Append(Path.GetFileName(s.DatPath))
          .Append("  ·  槽：").Append(s.SlotDisplayName)
          .Append("  ·  ").Append(s.Notes.Count > 0 ? string.Join(" ", s.Notes.ToArray()) : "");
        SetFooter(sb.ToString());
        UpdateSaveEnabled();
    }

    /// <summary>重建表格；preserve=true 时保留用户已填的新值与勾选状态。</summary>
    private void RebuildGrid(bool preserve)
    {
        var keepValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var keepChecked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!preserve)
        {
            _enteredValues.Clear();
            _checkedCodes.Clear();
        }
        else
        {
            // 先把当前表格里的值并入缓存（缓存里还留着被隐藏行的值）
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var s = row.Tag as FavSlot;
                if (s == null) continue;
                string text = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
                _enteredValues[s.Code] = text;
                if (row.Cells[ColCheck].Value is bool b && b) _checkedCodes.Add(s.Code);
                else _checkedCodes.Remove(s.Code);
            }
        }

        foreach (var kv in _enteredValues) keepValues[kv.Key] = kv.Value;
        foreach (var code in _checkedCodes) keepChecked.Add(code);

        _gridLocked = true;
        try
        {
            _grid.Rows.Clear();
            if (_session == null) return;

            foreach (var slot in _session.FavSlots)
            {
                // legacy-alias 旧键别名默认不显示（游戏读档会自动并到新键）
                if (slot.IsLegacyAlias && !_chkShowLegacy.Checked) continue;

                int idx = _grid.Rows.Add();
                var row = _grid.Rows[idx];
                row.Tag = slot;

                string kept;
                bool hasKept = keepValues.TryGetValue(slot.Code, out kept);
                row.Cells[ColCheck].Value = keepChecked.Contains(slot.Code);
                row.Cells[ColCode].Value = slot.Code;
                row.Cells[ColName].Value = slot.DisplayName;
                row.Cells[ColCurrent].Value = slot.CurrentText;
                row.Cells[ColNew].Value = hasKept
                    ? kept
                    : (slot.ExistsInSave ? slot.Current.Value.ToString(CultureInfo.InvariantCulture) : string.Empty);
                row.Cells[ColStatus].Value = slot.BaseStatus;
                row.Cells[ColStatus].Style.ForeColor = slot.ExistsInSave ? DimColor : NewKeyColor;
            }
            _grid.ClearSelection();
        }
        finally
        {
            _gridLocked = false;
        }

        UpdateAllRowStates();
    }

    // ---------------- 行状态 ----------------

    private void UpdateRowState(DataGridViewRow row)
    {
        if (row == null) return;
        var slot = row.Tag as FavSlot;
        if (slot == null) return;

        string text = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture);
        text = text == null ? string.Empty : text.Trim();

        string status;
        Color color = Color.FromArgb(40, 40, 40);
        bool valid = true;

        if (text.Length == 0)
        {
            status = slot.ExistsInSave ? "未修改" : "无记录（不填则不写入）";
            color = DimColor;
        }
        else
        {
            int v;
            if (!FavValue.TryParse(text, out v))
            {
                status = "格式错误：需要整数（" + FavValue.RangeText + "）";
                color = WarnColor;
                valid = false;
            }
            else if (!FavValue.InRange(v))
            {
                status = "超出范围（" + FavValue.RangeText + "）";
                color = WarnColor;
                valid = false;
            }
            else if (slot.ExistsInSave && slot.Current.HasValue && slot.Current.Value == v)
            {
                status = "未修改";
                color = DimColor;
            }
            else if (!slot.ExistsInSave)
            {
                status = "将新增：" + v.ToString(CultureInfo.InvariantCulture);
                color = NewKeyColor;
            }
            else
            {
                status = "改：" + slot.CurrentText + " → " + v.ToString(CultureInfo.InvariantCulture);
                color = OkColor;
            }
        }

        row.Cells[ColStatus].Value = status;
        row.Cells[ColStatus].Style.ForeColor = color;
        row.Cells[ColNew].Style.ForeColor = valid ? SystemColors.WindowText : WarnColor;
        row.ErrorText = valid ? string.Empty : status;
    }

    private void UpdateAllRowStates()
    {
        foreach (DataGridViewRow row in _grid.Rows) UpdateRowState(row);
    }

    // ---------------- 网格事件 ----------------

    private void Grid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
    {
        if (_gridLocked || e.RowIndex < 0) return;

        var row = _grid.Rows[e.RowIndex];
        var slot = row.Tag as FavSlot;

        if (e.ColumnIndex == ColNew)
        {
            if (slot != null) _enteredValues[slot.Code] = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            UpdateRowState(row);
        }
        else if (e.ColumnIndex == ColCheck)
        {
            if (slot != null)
            {
                bool isChecked = row.Cells[ColCheck].Value is bool b && b;
                if (isChecked) _checkedCodes.Add(slot.Code); else _checkedCodes.Remove(slot.Code);
            }
        }
    }

    private void Grid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
    {
        if (_gridLocked || e.RowIndex < 0) return;
        if (e.ColumnIndex == ColNew)
            UpdateRowState(_grid.Rows[e.RowIndex]);
    }

    private void Grid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
    {
        if (!_grid.IsCurrentCellDirty) return;
        if (_grid.CurrentCell is DataGridViewCheckBoxCell)
            _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    private void Grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
    {
        AppLog.Warn("表格输入错误（行 " + e.RowIndex + " 列 " + e.ColumnIndex + "）：" + e.Exception.Message);
        e.ThrowException = false;
    }

    // ---------------- 顶部按钮 ----------------

    private void Browse_Click(object sender, EventArgs e)
    {
        using (var dlg = new OpenFileDialog())
        {
            dlg.Title = "选择 SaveData.dat";
            dlg.Filter = "存档文件 (*.dat)|*.dat|所有文件 (*.*)|*.*";
            dlg.CheckFileExists = true;
            try
            {
                string current = _txtPath.Text;
                if (!string.IsNullOrWhiteSpace(current))
                {
                    var dir = Path.GetDirectoryName(current);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                }
            }
            catch { }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _txtPath.Text = dlg.FileName;
            BeginLoad(dlg.FileName, null, silent: false);
        }
    }

    private void Reload_Click(object sender, EventArgs e)
    {
        string path = _txtPath.Text;
        if (string.IsNullOrWhiteSpace(path))
        {
            MessageBox.Show(this, "请先填写或选择 SaveData.dat 的路径。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string slot = _session == null ? null : _session.SlotKey;
        BeginLoad(path, slot, silent: false);
    }

    private void ReloadNames_Click(object sender, EventArgs e)
    {
        bool changed = CharacterCatalog.Reload(true);
        UpdateCatalogLabel();
        ApplyCatalogToGrid();
        SetFooter(changed ? "角色表已重新加载。" : "角色表内容没有变化。");
        AppLog.Info("手动重新加载角色表：" + (changed ? "有变化" : "无变化") + "，来源 " + (CharacterCatalog.LoadedPath ?? "(内置代号)"));
    }

    /// <summary>角色表变化后刷新表格（保留用户已填的新值与勾选）。</summary>
    private void ApplyCatalogToGrid()
    {
        if (_session == null) return;
        _session.Rediscover();
        RebuildGrid(true);
    }

    private void ShowLegacy_CheckedChanged(object sender, EventArgs e)
    {
        if (_session == null) return;
        RebuildGrid(true);
        SetFooter(_chkShowLegacy.Checked
            ? "已显示 4 条旧键别名（legacy-alias）。注意：游戏读档会把旧键并到新键，两个都改容易自相矛盾。"
            : "已隐藏旧键别名，只显示 14 条常规角色。");
        AppLog.Info("旧键别名显示切换：" + (_chkShowLegacy.Checked ? "显示" : "隐藏"));
    }

    private void Slot_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (_suppressSlotEvent || _busy || _session == null) return;
        var choice = _cboSlot.SelectedItem as SlotChoice;
        if (choice == null) return;
        if (string.Equals(choice.Key, _session.SlotKey, StringComparison.OrdinalIgnoreCase)) return;

        if (CountPendingChanges() > 0)
        {
            var r = MessageBox.Show(this,
                "切换存档槽会丢弃当前未写入的修改，继续吗？",
                "切换存档槽", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes)
            {
                _suppressSlotEvent = true;
                try { SelectSlotInCombo(_session.SlotKey); }
                finally { _suppressSlotEvent = false; }
                return;
            }
        }

        AppLog.Info("切换存档槽：" + _session.SlotKey + " → " + choice.Key);
        string path = _session.DatPath;
        BeginLoad(path, choice.Key, silent: false);
    }

    private void SelectSlotInCombo(string slotKey)
    {
        for (int i = 0; i < _cboSlot.Items.Count; i++)
        {
            var c = _cboSlot.Items[i] as SlotChoice;
            if (c != null && string.Equals(c.Key, slotKey, StringComparison.OrdinalIgnoreCase))
            {
                _cboSlot.SelectedIndex = i;
                return;
            }
        }
    }

    // ---------------- 批量 ----------------

    private void BatchChecked_Click(object sender, EventArgs e) => ApplyBatch(true);

    private void BatchAll_Click(object sender, EventArgs e) => ApplyBatch(false);

    private void ApplyBatch(bool onlyChecked)
    {
        if (_session == null)
        {
            Info("请先载入存档。");
            return;
        }

        int v = (int)_numBatch.Value;
        if (!FavValue.InRange(v))
        {
            MessageBox.Show(this, "批量值超出范围（" + FavValue.RangeText + "）。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _gridLocked = true;
        int count = 0;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (onlyChecked)
                {
                    bool isChecked = row.Cells[ColCheck].Value is bool b && b;
                    if (!isChecked) continue;
                }
                row.Cells[ColNew].Value = v.ToString(CultureInfo.InvariantCulture);
                count++;
            }
        }
        finally
        {
            _gridLocked = false;
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            var s = row.Tag as FavSlot;
            if (s == null) continue;
            _enteredValues[s.Code] = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        UpdateAllRowStates();
        SetFooter((onlyChecked ? "已为勾选的 " : "已为全部 ") + count + " 行填入 " + v + "（尚未写入存档，记得点“保存到存档”）");
        AppLog.Info("批量填值：" + (onlyChecked ? "勾选行" : "全部行") + " → " + v + "，共 " + count + " 行");
    }

    private void ResetNew_Click(object sender, EventArgs e)
    {
        if (_session == null) return;
        _gridLocked = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var slot = row.Tag as FavSlot;
                if (slot != null && slot.ExistsInSave && slot.Current.HasValue)
                    row.Cells[ColNew].Value = slot.Current.Value.ToString(CultureInfo.InvariantCulture);
                else
                    row.Cells[ColNew].Value = string.Empty;
            }
        }
        finally
        {
            _gridLocked = false;
        }
        _enteredValues.Clear();
        UpdateAllRowStates();
        SetFooter("已把“新好感度”重置为当前值。");
    }

    private void CheckAll_Click(object sender, EventArgs e) => SetAllChecked(true);

    private void UncheckAll_Click(object sender, EventArgs e) => SetAllChecked(false);

    private void SetAllChecked(bool value)
    {
        _checkedCodes.Clear();
        if (value)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var s = row.Tag as FavSlot;
                if (s != null) _checkedCodes.Add(s.Code);
            }
        }

        _gridLocked = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows) row.Cells[ColCheck].Value = value;
        }
        finally
        {
            _gridLocked = false;
        }
        SetFooter(value ? "已勾选全部行。" : "已取消全部勾选。");
    }

    // ---------------- 保存 ----------------

    private List<FavEdit> CollectEdits(out List<string> problems, out List<FavSlot> changed)
    {
        problems = new List<string>();
        changed = new List<FavSlot>();
        var edits = new List<FavEdit>();
        if (_session == null) return edits;

        foreach (DataGridViewRow row in _grid.Rows)
        {
            var slot = row.Tag as FavSlot;
            if (slot == null) continue;

            string text = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture);
            text = text == null ? string.Empty : text.Trim();
            if (text.Length == 0) continue;

            int v;
            if (!FavValue.TryParse(text, out v))
            {
                problems.Add(slot.DisplayName + "（" + slot.Code + "）：[" + text + "] 不是整数");
                continue;
            }
            if (!FavValue.InRange(v))
            {
                problems.Add(slot.DisplayName + "（" + slot.Code + "）：" + v + " 超出范围 " + FavValue.RangeText);
                continue;
            }
            if (slot.ExistsInSave && slot.Current.HasValue && slot.Current.Value == v) continue;

            edits.Add(new FavEdit
            {
                Code = slot.Code,
                SaveKey = slot.SaveKey,
                OldValue = slot.ExistsInSave && slot.Current.HasValue ? slot.Current.Value : 0,
                NewValue = v
            });
            changed.Add(slot);
        }
        return edits;
    }

    private int CountPendingChanges()
    {
        if (_session == null || _grid.Rows.Count == 0) return 0;
        int n = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var slot = row.Tag as FavSlot;
            if (slot == null) continue;
            string text = Convert.ToString(row.Cells[ColNew].Value, CultureInfo.InvariantCulture);
            text = text == null ? string.Empty : text.Trim();
            if (text.Length == 0) continue;
            int v;
            if (!FavValue.TryParse(text, out v)) { n++; continue; }
            if (slot.ExistsInSave && slot.Current.HasValue && slot.Current.Value == v) continue;
            n++;
        }
        return n;
    }

    /// <summary>把好感度页与属性页的改动合成一份列表（同一份存档、一次写盘）。</summary>
    private List<EditLine> CollectAllEdits(out List<string> problems)
    {
        problems = new List<string>();
        var all = new List<EditLine>();

        List<string> p1;
        List<FavSlot> changed;
        var favEdits = CollectEdits(out p1, out changed);
        for (int i = 0; i < favEdits.Count; i++)
        {
            all.Add(new EditLine
            {
                Edit = favEdits[i],
                Group = "好感度",
                Display = changed[i] == null ? favEdits[i].Code : changed[i].DisplayName
            });
        }
        problems.AddRange(p1);

        List<string> p2;
        var propLines = CollectPropertyEdits(out p2);
        all.AddRange(propLines);
        problems.AddRange(p2);

        return all;
    }

    private void Save_Click(object sender, EventArgs e)
    {
        if (_busy) return;
        if (_session == null)
        {
            Info("请先载入存档。");
            return;
        }

        if (SaveFileCodec.IsGameRunning())
        {
            AppLog.Warn("保存被拒：游戏正在运行");
            MessageBox.Show(this, "检测到游戏正在运行。" + Environment.NewLine + Environment.NewLine + "请先完全退出游戏（含后台的启动器进程）再保存，否则存档会被游戏覆盖或写入失败。", "请先退出游戏", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            RefreshGameState();
            return;
        }

        List<string> problems;
        var lines = CollectAllEdits(out problems);

        if (problems.Count > 0)
        {
            AppLog.Warn("保存前校验发现问题：" + string.Join("；", problems.ToArray()));
            MessageBox.Show(this,
                "有 " + problems.Count + " 处输入不合法，请先修正：" + Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine, problems.GetRange(0, Math.Min(12, problems.Count)).ToArray()),
                "无法保存", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (lines.Count == 0)
        {
            Info("没有需要写入的改动。");
            SetFooter("没有需要写入的改动。");
            return;
        }

        var edits = new List<FavEdit>();
        int favCount = 0, propCount = 0;
        foreach (var l in lines)
        {
            edits.Add(l.Edit);
            if (l.Group == "属性") propCount++; else favCount++;
        }

        var sb = new StringBuilder();
        sb.Append("确认把下列 ").Append(lines.Count).Append(" 处改动写入存档？")
          .Append("（好感度 ").Append(favCount).Append(" 处，属性 ").Append(propCount).Append(" 处）")
          .Append(Environment.NewLine).Append(Environment.NewLine);
        sb.Append("存档槽：").Append(_session.SlotDisplayName).Append(Environment.NewLine);
        sb.Append("文  件：").Append(_session.DatPath).Append(Environment.NewLine).Append(Environment.NewLine);

        int shown = 0;
        foreach (var grp in new[] { "好感度", "属性" })
        {
            bool any = false;
            foreach (var l in lines) { if (l.Group == grp) { any = true; break; } }
            if (!any) continue;
            sb.Append("【").Append(grp).Append("】").Append(Environment.NewLine);
            foreach (var l in lines)
            {
                if (l.Group != grp) continue;
                if (shown >= 18)
                {
                    sb.Append("…（其余 ").Append(lines.Count - 18).Append(" 处详见日志）").Append(Environment.NewLine);
                    shown = int.MaxValue;
                    break;
                }
                sb.Append("· ").Append(l.Display).Append("：")
                  .Append(l.Edit.OldValue.ToString(CultureInfo.InvariantCulture))
                  .Append(" → ").Append(l.Edit.NewValue.ToString(CultureInfo.InvariantCulture));
                if (l.IsNew) sb.Append("  [新增]");
                sb.Append(Environment.NewLine);
                shown++;
            }
            if (shown == int.MaxValue) break;
        }
        sb.Append(Environment.NewLine).Append("写入前会自动备份原存档；写入后立刻重新解密校验，一旦发现异常会用备份还原。");

        var answer = MessageBox.Show(this, sb.ToString(), "二次确认：写入存档",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            AppLog.Info("用户在二次确认时取消保存");
            SetFooter("已取消保存。");
            return;
        }

        EditBuildResult plan;
        try
        {
            plan = _session.Build(edits, PropertyCatalog.IsWritableDataKey);
        }
        catch (Exception ex)
        {
            AppLog.Error("构造修改后的存档失败", ex);
            MessageBox.Show(this, ErrorText.For(ex, "准备写入"), "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        AppLog.Info("准备写入：槽 " + _session.SlotKey + "，改动 " + plan.Applied.Count + " 处，跳过 " + plan.Skipped.Count + " 处");
        foreach (var s in plan.Skipped) AppLog.Info("  跳过：" + s);
        foreach (var a in plan.Applied) AppLog.Info("  改动：" + a.ToString());

        if (!plan.GuardOk)
        {
            AppLog.Warn("安全守卫拒绝写入：" + plan.GuardMessage);
            foreach (var d in plan.UnexpectedDiffs) AppLog.Warn("  非预期差异：" + d.ToString());
            foreach (var d in plan.Disallowed) AppLog.Warn("  白名单外键：" + d);
            MessageBox.Show(this,
                (plan.GuardMessage ?? "安全校验未通过，已拒绝写入。") + Environment.NewLine + Environment.NewLine +
                plan.DescribeUnexpected() + Environment.NewLine + Environment.NewLine +
                "为保护存档，本次没有写入任何内容。", "已拒绝写入", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetFooter("安全校验未通过，未写入。");
            return;
        }

        string datPath = _session.DatPath;
        string slotKey = _session.SlotKey;

        _busy = true;
        Cursor = Cursors.WaitCursor;
        SaveOutcome outcome;
        try
        {
            outcome = FavChangeEngine.ExecuteSave(_session, plan);
        }
        catch (Exception ex)
        {
            AppLog.Error("保存过程异常", ex);
            outcome = new SaveOutcome { Ok = false, ErrorText = ErrorText.For(ex, "保存存档") };
        }
        finally
        {
            _busy = false;
            Cursor = Cursors.Default;
        }

        if (!outcome.Ok)
        {
            AppLog.Warn("保存失败：" + outcome.ErrorText);
            RefreshGameState();
            string backupLine = string.IsNullOrEmpty(outcome.BackupPath) ? "(无)" : outcome.BackupPath;
            MessageBox.Show(this,
                (outcome.ErrorText ?? "保存失败。") + Environment.NewLine + Environment.NewLine + "自动备份：" + backupLine,
                "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetFooter("保存失败：" + (outcome.ErrorText ?? "").Replace(Environment.NewLine, " "));
            BeginLoad(datPath, slotKey, silent: true);
            return;
        }

        AppLog.Info("保存成功：改动 " + plan.Applied.Count + " 处；备份 " + outcome.BackupPath);
        foreach (var n in outcome.Notes) AppLog.Info("  校验：" + n);

        var ok = new StringBuilder();
        ok.Append("已写入存档成功。").Append(Environment.NewLine).Append(Environment.NewLine);
        ok.Append("写入改动：").Append(plan.Applied.Count).Append(" 处").Append(Environment.NewLine);
        ok.Append("存档槽：").Append(_session.SlotDisplayName).Append(Environment.NewLine);
        ok.Append("自动备份：").Append(Environment.NewLine).Append(outcome.BackupPath ?? "(无)").Append(Environment.NewLine).Append(Environment.NewLine);
        foreach (var n in outcome.Notes) ok.Append(n).Append(Environment.NewLine);
        MessageBox.Show(this, ok.ToString(), "保存成功", MessageBoxButtons.OK, MessageBoxIcon.Information);

        SetFooter("保存成功：" + plan.Applied.Count + " 处已写入，备份 " + Path.GetFileName(outcome.BackupPath ?? ""));
        BeginLoad(datPath, slotKey, silent: true);
    }

    // ---------------- 备份/导出/日志 ----------------

    private void Restore_Click(object sender, EventArgs e)
    {
        if (_session == null)
        {
            Info("请先载入存档。");
            return;
        }
        if (SaveFileCodec.IsGameRunning())
        {
            MessageBox.Show(this, "游戏正在运行，请先完全退出游戏再还原存档。", "请先退出游戏", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string latest = FavChangeEngine.FindLatestBackup(_session.DatPath);
        if (string.IsNullOrEmpty(latest))
        {
            MessageBox.Show(this,
                "没有找到备份。" + Environment.NewLine + Environment.NewLine + "备份目录：" + (FavChangeEngine.BackupDirectory(_session.DatPath) ?? "(未知)"),
                "无备份", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string when = File.GetLastWriteTime(latest).ToString("yyyy-MM-dd HH:mm:ss");
        string text = "确认用下面这份备份覆盖当前存档？" + Environment.NewLine + Environment.NewLine +
                      "备份文件：" + Path.GetFileName(latest) + Environment.NewLine +
                      "备份时间：" + when + Environment.NewLine +
                      "存档位置：" + _session.DatPath + Environment.NewLine + Environment.NewLine +
                      "覆盖前会先把“当前存档”再备份一份，所以这一步也能撤回。";
        var answer = MessageBox.Show(this, text, "二次确认：还原备份",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;

        string datPath = _session.DatPath;
        string slotKey = _session.SlotKey;

        _busy = true;
        Cursor = Cursors.WaitCursor;
        try
        {
            string safety = SaveFileCodec.Backup(datPath);
            AppLog.Info("还原前先备份当前存档：" + safety);
            File.Copy(latest, datPath, overwrite: true);
            AppLog.Info("已还原备份：" + latest + " → " + datPath);
            MessageBox.Show(this,
                "已还原。" + Environment.NewLine + Environment.NewLine +
                "使用的备份：" + latest + Environment.NewLine +
                "还原前另存的备份：" + safety,
                "还原成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
            SetFooter("已还原备份 " + Path.GetFileName(latest));
        }
        catch (Exception ex)
        {
            AppLog.Error("还原备份失败", ex);
            MessageBox.Show(this, ErrorText.For(ex, "还原备份"), "还原失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
            Cursor = Cursors.Default;
        }

        BeginLoad(datPath, slotKey, silent: true);
    }

    private void Export_Click(object sender, EventArgs e)
    {
        if (_session == null)
        {
            Info("请先载入存档。");
            return;
        }

        using (var dlg = new SaveFileDialog())
        {
            dlg.Title = "导出明文 JSON";
            dlg.Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*";
            dlg.InitialDirectory = AppContext.BaseDirectory;
            dlg.FileName = Path.GetFileNameWithoutExtension(_session.DatPath) + "_明文_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json";
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                var root = JsonNode.Parse(_session.OriginalFileJson);
                string pretty = root == null
                    ? _session.OriginalFileJson
                    : root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(dlg.FileName, pretty, new UTF8Encoding(false));
                AppLog.Info("已导出明文 JSON：" + dlg.FileName);
                MessageBox.Show(this, "已导出：" + Environment.NewLine + dlg.FileName, "导出成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                SetFooter("已导出明文 JSON：" + dlg.FileName);
            }
            catch (Exception ex)
            {
                AppLog.Error("导出明文 JSON 失败", ex);
                MessageBox.Show(this, ErrorText.For(ex, "导出明文 JSON"), "导出失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void ViewLog_Click(object sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(AppLog.LogFile) || !File.Exists(AppLog.LogFile))
        {
            Info("还没有日志文件。");
            return;
        }
        ShellOpen(AppLog.LogFile);
    }

    private void OpenLogDir_Click(object sender, EventArgs e)
    {
        if (string.IsNullOrEmpty(AppLog.LogDirectory) || !Directory.Exists(AppLog.LogDirectory))
        {
            Info("还没有日志目录。");
            return;
        }
        ShellOpen(AppLog.LogDirectory);
    }

    private static void ShellOpen(string path)
    {
        try
        {
            bool exists = (!string.IsNullOrEmpty(path)) && (File.Exists(path) || Directory.Exists(path));
            if (!exists)
            {
                MessageBox.Show("路径不存在：" + path, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var psi = new ProcessStartInfo { FileName = path, UseShellExecute = true };
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            AppLog.Error("打开路径失败：" + path, ex);
            MessageBox.Show("打开失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ---------------- 状态刷新 ----------------

    private void Timer_Tick(object sender, EventArgs e)
    {
        try
        {
            RefreshGameState();

            if (CharacterCatalog.Reload(false))
            {
                AppLog.Info("检测到角色表变化，自动重新加载");
                UpdateCatalogLabel();
                ApplyCatalogToGrid();
            }

            if (PropertyCatalog.Reload(false))
            {
                AppLog.Info("检测到属性表变化，自动重新加载");
                RebuildPropertyGrid(true);
                if (_liveSave != null) RebuildLiveGrid(true);
            }

            if (_liveProc != null && !MemEdit.GameProcess.IsRunning())
            {
                AppLog.Warn("定时器发现游戏进程已退出，断开实时连接");
                DisconnectLive("游戏已退出");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("定时刷新异常：" + ex.Message);
        }
    }

    private void RefreshGameState()
    {
        bool running = false;
        try { running = SaveFileCodec.IsGameRunning(); }
        catch (Exception ex) { AppLog.Warn("检测游戏进程失败：" + ex.Message); }

        if (running != _lastGameRunning)
        {
            AppLog.Info("游戏运行状态：" + (running ? "运行中（保存按钮已禁用）" : "未运行"));
            _lastGameRunning = running;
        }

        if (running)
        {
            _lblGame.Text = "⚠ 游戏正在运行 —— 请先完全退出游戏再保存";
            _lblGame.ForeColor = WarnColor;
        }
        else
        {
            _lblGame.Text = "✔ 游戏未运行，可以保存";
            _lblGame.ForeColor = OkColor;
        }
        UpdateSaveEnabled();
    }

    private void UpdateSaveEnabled()
    {
        bool hasSession = _session != null;
        _btnSave.Enabled = !_busy && !_lastGameRunning && hasSession;
        _btnRestore.Enabled = !_busy && hasSession;
        _btnExport.Enabled = !_busy && hasSession;
        _btnReload.Enabled = !_busy;
        _btnBrowse.Enabled = !_busy;
        _cboSlot.Enabled = !_busy && hasSession && _session.Slots.Count > 1;
        _btnBatchChecked.Enabled = hasSession;
        _btnBatchAll.Enabled = hasSession;
        _btnResetNew.Enabled = hasSession;
        _btnCheckAll.Enabled = hasSession;
        _btnUncheckAll.Enabled = hasSession;
        _numBatch.Enabled = hasSession;

        _btnPropBatchChecked.Enabled = hasSession;
        _btnPropBatchAll.Enabled = hasSession;
        _btnPropReset.Enabled = hasSession;
        _btnPropCheckAll.Enabled = hasSession;
        _btnPropUncheckAll.Enabled = hasSession;
        _numPropBatch.Enabled = hasSession;
        _cboPropGroup.Enabled = hasSession;
    }

    private void UpdateCatalogLabel()
    {
        var list = CharacterCatalog.Current;
        int withName = 0;
        foreach (var c in list) if (!string.IsNullOrWhiteSpace(c.Name)) withName++;

        string path = CharacterCatalog.LoadedPath;
        if (string.IsNullOrEmpty(path))
            _lblCatalog.Text = "内置代号兜底（" + list.Count + " 个角色，未找到 data/characters.json）";
        else
            _lblCatalog.Text = path + "（" + list.Count + " 个角色，其中中文名 " + withName + " 个）";

        if (!string.IsNullOrEmpty(CharacterCatalog.LastError) && !string.IsNullOrEmpty(path))
            _lblCatalog.Text += "  ｜  " + CharacterCatalog.LastError;
    }

    private void SetFooter(string message)
    {
        _lblFooter.Text = message;
    }

    private void Info(string message)
    {
        SetFooter(message);
        MessageBox.Show(this, message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>给自动化测试用：不走消息循环也能执行一遍启动载入流程。</summary>
    internal void RunStartupForAutomation(string initialPath) => OnFormLoad(initialPath);

    /// <summary>给自动化冒烟测试用：把当前状态写成一行（不弹窗）。</summary>
    public string DescribeState()
    {
        var sb = new StringBuilder();
        sb.Append("session=").Append(_session == null ? "无" : "有");
        if (_session != null)
        {
            sb.Append(";slot=").Append(_session.SlotKey);
            sb.Append(";slots=").Append(_session.Slots.Count);
            sb.Append(";rows=").Append(_grid.Rows.Count);
        }
        if (_grid.Rows.Count > 0)
        {
            var first = _grid.Rows[0].Tag as FavSlot;
            if (first != null)
            {
                sb.Append(";row1=").Append(first.Code).Append('/').Append(first.DisplayName);
                sb.Append(";row1New=").Append(Convert.ToString(_grid.Rows[0].Cells[ColNew].Value, CultureInfo.InvariantCulture));
            }
        }
        sb.Append(";legacyShown=").Append(_chkShowLegacy.Checked);
        sb.Append(";propRows=").Append(_propGrid.Rows.Count);
        if (_propGrid.Rows.Count > 0)
        {
            var ps = _propGrid.Rows[0].Tag as PropertySlot;
            if (ps != null) sb.Append(";propRow1=").Append(ps.Key).Append('/').Append(ps.DisplayName).Append('=').Append(ps.CurrentText);
        }
        sb.Append(";propCatalog=").Append(PropertyCatalog.All.Count);
        sb.Append(";liveConnected=").Append(_liveSave == null ? "否" : ("是 pid=" + (_liveProc == null ? "?" : _liveProc.Pid.ToString(CultureInfo.InvariantCulture))));
        sb.Append(";gameRunning=").Append(_lastGameRunning);
        sb.Append(";saveEnabled=").Append(_btnSave.Enabled);
        return sb.ToString();
    }
}
