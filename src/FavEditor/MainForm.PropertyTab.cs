using System.Globalization;
using System.Windows.Forms;

namespace Resp2FavEditor;

public sealed partial class MainForm
{
    private readonly BufferedDataGridView _propGrid = new BufferedDataGridView();
    private readonly ComboBox _cboPropGroup = new ComboBox();
    private readonly NumericUpDown _numPropBatch = new NumericUpDown();
    private readonly Button _btnPropBatchChecked = new Button();
    private readonly Button _btnPropBatchAll = new Button();
    private readonly Button _btnPropReset = new Button();
    private readonly Button _btnPropCheckAll = new Button();
    private readonly Button _btnPropUncheckAll = new Button();
    private readonly Label _lblPropInfo = new Label();
    private readonly List<PropertySlot> _propSlots = new List<PropertySlot>();
    private readonly Dictionary<string, string> _propEntered = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private bool _propGridLocked;
    private bool _propGroupFilling;

    private const int PColCheck = 0;
    private const int PColName = 1;
    private const int PColKey = 2;
    private const int PColCurrent = 3;
    private const int PColNew = 4;
    private const int PColRange = 5;
    private const int PColStatus = 6;

    // ---------------- 属性页 UI ----------------

    private TabPage BuildPropertyPage()
    {
        var page = new TabPage("属性（存档）") { BackColor = SystemColors.Window, Padding = new Padding(6) };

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

        var lblGroup = MakeLabel("分组：");
        lblGroup.Margin = new Padding(3, 9, 2, 3);
        _cboPropGroup.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboPropGroup.Width = 130;
        _cboPropGroup.Margin = new Padding(2, 6, 8, 4);
        _cboPropGroup.SelectedIndexChanged += PropGroup_Changed;

        var lblBatch = MakeLabel("批量设为：");
        lblBatch.Margin = new Padding(3, 9, 2, 3);
        _numPropBatch.Minimum = -2000000000;
        _numPropBatch.Maximum = 2000000000;
        _numPropBatch.Value = 999;
        _numPropBatch.Width = 110;
        _numPropBatch.Margin = new Padding(2, 6, 6, 4);

        InitButton(_btnPropBatchChecked, "应用到勾选行", PropBatchChecked_Click);
        InitButton(_btnPropBatchAll, "应用到全部行", PropBatchAll_Click);
        InitButton(_btnPropReset, "重置新值", PropReset_Click);
        InitButton(_btnPropCheckAll, "全选", PropCheckAll_Click);
        InitButton(_btnPropUncheckAll, "全不选", PropUncheckAll_Click);

        _lblPropInfo.AutoSize = true;
        _lblPropInfo.ForeColor = DimColor;
        _lblPropInfo.Margin = new Padding(3, 4, 3, 2);
        _lblPropInfo.Text = "属性表：检测中…";

        bar.Controls.Add(lblGroup);
        bar.Controls.Add(_cboPropGroup);
        bar.Controls.Add(lblBatch);
        bar.Controls.Add(_numPropBatch);
        bar.Controls.Add(_btnPropBatchChecked);
        bar.Controls.Add(_btnPropBatchAll);
        bar.Controls.Add(_btnPropReset);
        bar.Controls.Add(_btnPropCheckAll);
        bar.Controls.Add(_btnPropUncheckAll);

        ConfigGrid(_propGrid);
        _propGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "pCheck", HeaderText = "勾选", Width = 46,
            Resizable = DataGridViewTriState.False, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pName", HeaderText = "属性名", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 120, FillWeight = 40, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pKey", HeaderText = "键名", Width = 190, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pCur", HeaderText = "当前值", Width = 110, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pNew", HeaderText = "新值（可填）", Width = 120,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pRange", HeaderText = "范围", Width = 130, ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _propGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "pStatus", HeaderText = "状态", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 150, FillWeight = 45, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });

        _propGrid.CellValueChanged += PropGrid_CellValueChanged;
        _propGrid.CellEndEdit += PropGrid_CellEndEdit;
        _propGrid.CurrentCellDirtyStateChanged += PropGrid_CurrentCellDirtyStateChanged;
        _propGrid.DataError += Grid_DataError;

        layout.Controls.Add(bar, 0, 0);
        layout.Controls.Add(_lblPropInfo, 0, 1);
        layout.Controls.Add(_propGrid, 0, 2);
        page.Controls.Add(layout);
        return page;
    }

    /// <summary>属性页与实时页共用的表格外观。</summary>
    private void ConfigGrid(DataGridView grid)
    {
        grid.Dock = DockStyle.Fill;
        grid.Margin = new Padding(0, 2, 0, 2);
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = true;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.AutoGenerateColumns = false;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.BackgroundColor = SystemColors.Window;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 249, 251);
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font(Font.FontFamily, Font.Size, FontStyle.Bold);
    }

    // ---------------- 属性页逻辑 ----------------

    private void RebuildPropertyGrid(bool preserve)
    {
        if (preserve)
        {
            foreach (DataGridViewRow row in _propGrid.Rows)
            {
                var s = row.Tag as PropertySlot;
                if (s == null) continue;
                _propEntered[s.FullKey] = Convert.ToString(row.Cells[PColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }
        else
        {
            _propEntered.Clear();
        }

        _propSlots.Clear();
        if (_session != null)
        {
            var root = SaveSession.GetSlotRoot(_session.Doc, _session.SlotKey);
            _propSlots.AddRange(PropertySlot.Discover(root));
        }

        RefreshPropGroupChoices();
        string filter = _cboPropGroup.SelectedItem as string;

        _propGridLocked = true;
        int shown = 0;
        try
        {
            _propGrid.Rows.Clear();
            foreach (var s in _propSlots)
            {
                if (!string.IsNullOrEmpty(filter) && filter != "全部" && !string.Equals(s.Group ?? "其它", filter, StringComparison.Ordinal)) continue;

                int idx = _propGrid.Rows.Add();
                var row = _propGrid.Rows[idx];
                row.Tag = s;
                row.Cells[PColCheck].Value = false;
                row.Cells[PColName].Value = s.DisplayName;
                row.Cells[PColKey].Value = s.Key;
                row.Cells[PColCurrent].Value = s.CurrentText;
                row.Cells[PColRange].Value = s.RangeText;
                string kept;
                row.Cells[PColNew].Value = _propEntered.TryGetValue(s.FullKey, out kept)
                    ? kept
                    : s.CurrentText;
                shown++;
            }
            _propGrid.ClearSelection();
        }
        finally
        {
            _propGridLocked = false;
        }

        UpdateAllPropertyRowStates();
        UpdatePropertyInfoLabel(shown);
        UpdateSaveEnabled();
    }

    private void RefreshPropGroupChoices()
    {
        var groups = new List<string>();
        groups.Add("全部");
        foreach (var p in PropertyCatalog.All)
        {
            string g = string.IsNullOrWhiteSpace(p.Group) ? "其它" : p.Group;
            if (!groups.Contains(g)) groups.Add(g);
        }
        foreach (var s in _propSlots)
        {
            string g = string.IsNullOrWhiteSpace(s.Group) ? "其它" : s.Group;
            if (!groups.Contains(g)) groups.Add(g);
        }

        string current = _cboPropGroup.SelectedItem as string;
        if (string.IsNullOrEmpty(current) || !groups.Contains(current)) current = "全部";

        _propGroupFilling = true;
        try
        {
            _cboPropGroup.Items.Clear();
            foreach (var g in groups) _cboPropGroup.Items.Add(g);
            _cboPropGroup.SelectedItem = current;
        }
        finally
        {
            _propGroupFilling = false;
        }
    }

    private void UpdatePropertyInfoLabel(int shown)
    {
        string source = PropertyCatalog.LoadedPath;
        string src = string.IsNullOrEmpty(source) ? "未找到 data/properties.json（显示原始枚举名）" : source;
        int known = PropertyCatalog.All.Count;
        _lblPropInfo.Text = "属性来源：" + src + "；已收录 " + known + " 项；当前槽有 " + _propSlots.Count + " 项，显示 " + shown + " 行";
        if (!string.IsNullOrEmpty(PropertyCatalog.LastError) && !string.IsNullOrEmpty(source))
            _lblPropInfo.Text += "  ｜  " + PropertyCatalog.LastError;
    }

    private void UpdatePropertyRowState(DataGridViewRow row)
    {
        if (row == null) return;
        var slot = row.Tag as PropertySlot;
        if (slot == null) return;

        string text = Convert.ToString(row.Cells[PColNew].Value, CultureInfo.InvariantCulture);
        text = text == null ? string.Empty : text.Trim();

        string status;
        Color color = DimColor;
        bool valid = true;

        if (text.Length == 0)
        {
            status = "未修改";
        }
        else
        {
            int v;
            if (!FavValue.TryParse(text, out v))
            {
                status = "格式错误：需要整数";
                color = WarnColor;
                valid = false;
            }
            else if (!slot.RangeOk(v))
            {
                status = "超出范围（" + slot.RangeText + "）";
                color = WarnColor;
                valid = false;
            }
            else if (slot.Current.HasValue && slot.Current.Value == v)
            {
                status = "未修改";
            }
            else
            {
                status = "改：" + slot.CurrentText + " → " + v.ToString(CultureInfo.InvariantCulture);
                color = OkColor;
            }
        }

        row.Cells[PColStatus].Value = status;
        row.Cells[PColStatus].Style.ForeColor = color;
        row.Cells[PColNew].Style.ForeColor = valid ? SystemColors.WindowText : WarnColor;
        row.ErrorText = valid ? string.Empty : status;
    }

    private void UpdateAllPropertyRowStates()
    {
        foreach (DataGridViewRow row in _propGrid.Rows) UpdatePropertyRowState(row);
    }

    private void PropGrid_CellValueChanged(object sender, DataGridViewCellEventArgs e)
    {
        if (_propGridLocked || e.RowIndex < 0) return;
        var row = _propGrid.Rows[e.RowIndex];
        var slot = row.Tag as PropertySlot;
        if (e.ColumnIndex == PColNew)
        {
            if (slot != null) _propEntered[slot.FullKey] = Convert.ToString(row.Cells[PColNew].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            UpdatePropertyRowState(row);
        }
    }

    private void PropGrid_CellEndEdit(object sender, DataGridViewCellEventArgs e)
    {
        if (_propGridLocked || e.RowIndex < 0) return;
        if (e.ColumnIndex == PColNew) UpdatePropertyRowState(_propGrid.Rows[e.RowIndex]);
    }

    private void PropGrid_CurrentCellDirtyStateChanged(object sender, EventArgs e)
    {
        if (!_propGrid.IsCurrentCellDirty) return;
        if (_propGrid.CurrentCell is DataGridViewCheckBoxCell)
            _propGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    private void PropGroup_Changed(object sender, EventArgs e)
    {
        if (_propGroupFilling) return;
        RebuildPropertyGrid(true);
        SetFooter("属性分组筛选：" + (_cboPropGroup.SelectedItem as string ?? "全部"));
    }

    private void PropBatchChecked_Click(object sender, EventArgs e) => ApplyPropBatch(true);
    private void PropBatchAll_Click(object sender, EventArgs e) => ApplyPropBatch(false);

    private void ApplyPropBatch(bool onlyChecked)
    {
        if (_session == null)
        {
            Info("请先载入存档。");
            return;
        }

        int v = (int)_numPropBatch.Value;
        _propGridLocked = true;
        int count = 0;
        try
        {
            foreach (DataGridViewRow row in _propGrid.Rows)
            {
                if (onlyChecked && !(row.Cells[PColCheck].Value is bool b && b)) continue;
                row.Cells[PColNew].Value = v.ToString(CultureInfo.InvariantCulture);
                var s = row.Tag as PropertySlot;
                if (s != null) _propEntered[s.FullKey] = v.ToString(CultureInfo.InvariantCulture);
                count++;
            }
        }
        finally
        {
            _propGridLocked = false;
        }

        UpdateAllPropertyRowStates();
        SetFooter((onlyChecked ? "已为勾选的 " : "已为全部 ") + count + " 行属性填入 " + v + "（尚未写入存档）");
        AppLog.Info("属性批量填值：" + (onlyChecked ? "勾选行" : "全部行") + " → " + v + "，共 " + count + " 行");
    }

    private void PropReset_Click(object sender, EventArgs e)
    {
        _propEntered.Clear();
        RebuildPropertyGrid(false);
        SetFooter("已把属性的“新值”重置为当前值。");
    }

    private void PropCheckAll_Click(object sender, EventArgs e) => SetAllPropChecked(true);
    private void PropUncheckAll_Click(object sender, EventArgs e) => SetAllPropChecked(false);

    private void SetAllPropChecked(bool value)
    {
        _propGridLocked = true;
        try
        {
            foreach (DataGridViewRow row in _propGrid.Rows) row.Cells[PColCheck].Value = value;
        }
        finally
        {
            _propGridLocked = false;
        }
        SetFooter(value ? "已勾选全部属性行。" : "已取消全部属性勾选。");
    }

    private List<EditLine> CollectPropertyEdits(out List<string> problems)
    {
        problems = new List<string>();
        var lines = new List<EditLine>();
        if (_session == null) return lines;

        foreach (DataGridViewRow row in _propGrid.Rows)
        {
            var slot = row.Tag as PropertySlot;
            if (slot == null) continue;

            string text = Convert.ToString(row.Cells[PColNew].Value, CultureInfo.InvariantCulture);
            text = text == null ? string.Empty : text.Trim();
            if (text.Length == 0) continue;

            int v;
            if (!FavValue.TryParse(text, out v))
            {
                problems.Add(slot.DisplayName + "（" + slot.Key + "）：[" + text + "] 不是整数");
                continue;
            }
            if (!slot.RangeOk(v))
            {
                problems.Add(slot.DisplayName + "（" + slot.Key + "）：" + v + " 超出范围 " + slot.RangeText);
                continue;
            }
            if (slot.Current.HasValue && slot.Current.Value == v) continue;

            lines.Add(new EditLine
            {
                Edit = new FavEdit
                {
                    Code = slot.DisplayName,
                    SaveKey = slot.FullKey,
                    OldValue = slot.Current ?? 0,
                    NewValue = v
                },
                Group = "属性",
                Display = slot.DisplayName,
                IsNew = !slot.Current.HasValue
            });
        }
        return lines;
    }

    private int CountPendingPropertyChanges()
    {
        if (_session == null) return 0;
        int n = 0;
        foreach (DataGridViewRow row in _propGrid.Rows)
        {
            var slot = row.Tag as PropertySlot;
            if (slot == null) continue;
            string text = Convert.ToString(row.Cells[PColNew].Value, CultureInfo.InvariantCulture);
            text = text == null ? string.Empty : text.Trim();
            if (text.Length == 0) continue;
            int v;
            if (!FavValue.TryParse(text, out v)) { n++; continue; }
            if (slot.Current.HasValue && slot.Current.Value == v) continue;
            n++;
        }
        return n;
    }
}
