namespace KeyDisplay.Core.KeyboardMap;

/// <summary>键盘视图单元格：单位网格坐标（ANSI 美式布局，x/y/w/h 以键宽为单位）。</summary>
public sealed record KeyCell(int Vk, string Label, double X, double Y, double W = 1, double H = 1)
{
    public double Right => X + W;
    public double Bottom => Y + H;
}

public enum KeyboardLayoutKind
{
    /// <summary>主键区 + F 区 + 方向键（紧凑）。</summary>
    Compact = 0,
    /// <summary>紧凑 + 编辑区 + 数字键盘（完整）。</summary>
    Full = 1,
}

/// <summary>
/// 键盘布局模型（纯几何，渲染由 UI 缩放；单测验证无重叠/覆盖完整）。
/// 布局为风格化 ANSI：行5 底排 + 方向键错落右下。
/// </summary>
public static class KeyboardLayoutModel
{
    public const double UnitWidth = 1;
    public const double CompactCols = 15;

    public static IReadOnlyList<KeyCell> GetCells(KeyboardLayoutKind kind) =>
        kind == KeyboardLayoutKind.Full ? FullLayout : CompactLayout;

    /// <summary>布局总尺寸（单位）。</summary>
    public static (double WidthUnits, double HeightUnits) GetExtent(KeyboardLayoutKind kind) =>
        // v1.0.7 O10：完整布局继承紧凑布局的 y=6 方向键，高度须为 7，否则方向键溢出容器。
        kind == KeyboardLayoutKind.Full ? (23, 7) : (15, 7);

    private static readonly KeyCell[] CompactLayout =
    [
        // y0 功能行
        new(0x1B, "Esc", 0, 0),
        new(0x70, "F1", 1.75, 0), new(0x71, "F2", 2.75, 0), new(0x72, "F3", 3.75, 0), new(0x73, "F4", 4.75, 0),
        new(0x74, "F5", 6.25, 0), new(0x75, "F6", 7.25, 0), new(0x76, "F7", 8.25, 0), new(0x77, "F8", 9.25, 0),
        new(0x78, "F9", 10.75, 0), new(0x79, "F10", 11.75, 0), new(0x7A, "F11", 12.75, 0), new(0x7B, "F12", 13.75, 0),
        // y1 数字行
        new(0xC0, "`", 0, 1),
        new(0x31, "1", 1, 1), new(0x32, "2", 2, 1), new(0x33, "3", 3, 1), new(0x34, "4", 4, 1), new(0x35, "5", 5, 1),
        new(0x36, "6", 6, 1), new(0x37, "7", 7, 1), new(0x38, "8", 8, 1), new(0x39, "9", 9, 1), new(0x30, "0", 10, 1),
        new(0xBD, "-", 11, 1), new(0xBB, "=", 12, 1), new(0x08, "⌫", 13, 1, 2, 1),
        // y2 QWERTY
        new(0x09, "Tab", 0, 2, 1.5, 1),
        new(0x51, "Q", 1.5, 2), new(0x57, "W", 2.5, 2), new(0x45, "E", 3.5, 2), new(0x52, "R", 4.5, 2),
        new(0x54, "T", 5.5, 2), new(0x59, "Y", 6.5, 2), new(0x55, "U", 7.5, 2), new(0x49, "I", 8.5, 2),
        new(0x4F, "O", 9.5, 2), new(0x50, "P", 10.5, 2),
        new(0xDB, "[", 11.5, 2), new(0xDD, "]", 12.5, 2), new(0xDC, "\\", 13.5, 2, 1.5, 1),
        // y3 ASDF
        new(0x14, "Caps", 0, 3, 1.75, 1),
        new(0x41, "A", 1.75, 3), new(0x53, "S", 2.75, 3), new(0x44, "D", 3.75, 3), new(0x46, "F", 4.75, 3),
        new(0x47, "G", 5.75, 3), new(0x48, "H", 6.75, 3), new(0x4A, "J", 7.75, 3), new(0x4B, "K", 8.75, 3),
        new(0x4C, "L", 9.75, 3), new(0xBA, ";", 10.75, 3), new(0xDE, "'", 11.75, 3),
        new(0x0D, "回车", 12.75, 3, 2.25, 1),
        // y4 ZXCV
        new(0xA0, "Shift", 0, 4, 2.25, 1),
        new(0x5A, "Z", 2.25, 4), new(0x58, "X", 3.25, 4), new(0x43, "C", 4.25, 4), new(0x56, "V", 5.25, 4),
        new(0x42, "B", 6.25, 4), new(0x4E, "N", 7.25, 4), new(0x4D, "M", 8.25, 4),
        new(0xBC, ",", 9.25, 4), new(0xBE, ".", 10.25, 4), new(0xBF, "/", 11.25, 4),
        new(0xA1, "Shift", 12.25, 4, 2.75, 1),
        // y5 底排
        new(0xA2, "Ctrl", 0, 5, 1.25, 1), new(0x5B, "Win", 1.25, 5, 1.25, 1), new(0xA4, "Alt", 2.5, 5, 1.25, 1),
        new(0x20, "空格", 3.75, 5, 6.25, 1),
        new(0xA5, "Alt", 10, 5, 1.25, 1), new(0x5C, "Win", 11.25, 5, 1.25, 1),
        new(0x5D, "菜单", 12.5, 5, 1.25, 1), new(0xA3, "Ctrl", 13.75, 5, 1.25, 1),
        // y6 方向键（错落右下）
        new(0x26, "↑", 9.5, 6), new(0x25, "←", 10.5, 6), new(0x28, "↓", 11.5, 6), new(0x27, "→", 12.5, 6),
    ];

    private static readonly KeyCell[] FullLayout = BuildFullLayout();

    private static KeyCell[] BuildFullLayout()
    {
        var list = new List<KeyCell>(CompactLayout);
        // 编辑簇（x15.5..17.5），y0: PrtSc/ScrLk/Pause → 放 numpad 上方独立处理如下
        // 导航两列簇
        list.Add(new KeyCell(0x2D, "Ins", 15.5, 0));
        list.Add(new KeyCell(0x2E, "Del", 16.5, 0));
        list.Add(new KeyCell(0x24, "Home", 15.5, 1));
        list.Add(new KeyCell(0x23, "End", 16.5, 1));
        list.Add(new KeyCell(0x21, "PgUp", 15.5, 2));
        list.Add(new KeyCell(0x22, "PgDn", 16.5, 2));
        // 数字键盘区（x18.25..21.25, y0..5）
        list.Add(new KeyCell(0x90, "NumLk", 18.25, 1));
        list.Add(new KeyCell(0x6F, "/", 19.25, 1));
        list.Add(new KeyCell(0x6A, "*", 20.25, 1));
        list.Add(new KeyCell(0x6D, "-", 21.25, 1));
        list.Add(new KeyCell(0x67, "7", 18.25, 2));
        list.Add(new KeyCell(0x68, "8", 19.25, 2));
        list.Add(new KeyCell(0x69, "9", 20.25, 2));
        list.Add(new KeyCell(0x6B, "+", 21.25, 2, 1, 2));
        list.Add(new KeyCell(0x64, "4", 18.25, 3));
        list.Add(new KeyCell(0x65, "5", 19.25, 3));
        list.Add(new KeyCell(0x66, "6", 20.25, 3));
        list.Add(new KeyCell(0x61, "1", 18.25, 4));
        list.Add(new KeyCell(0x62, "2", 19.25, 4));
        list.Add(new KeyCell(0x63, "3", 20.25, 4));
        list.Add(new KeyCell(0x60, "0", 18.25, 5, 2, 1));
        list.Add(new KeyCell(0x6E, ".", 20.25, 5));
        list.Add(new KeyCell(0x2C, "PrtSc", 18.25, 0));
        list.Add(new KeyCell(0x91, "ScrLk", 19.25, 0));
        list.Add(new KeyCell(0x13, "Pause", 20.25, 0));
        return [.. list];
    }
}
