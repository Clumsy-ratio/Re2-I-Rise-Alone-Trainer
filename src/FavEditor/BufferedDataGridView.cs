using System.Windows.Forms;

namespace Resp2FavEditor;

/// <summary>开了双缓冲的 DataGridView：批量填表/定时刷新时不闪烁。</summary>
public sealed class BufferedDataGridView : DataGridView
{
    public BufferedDataGridView()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }
}
