using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace StarlitNekoPet;

public partial class StarToyWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public StarToyWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        long exStyle = GetWindowExStyle(hwnd);
        SetWindowExStyle(hwnd, exStyle | WsExTransparent | WsExToolWindow | WsExNoActivate);
    }

    private static long GetWindowExStyle(IntPtr hwnd)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hwnd, GwlExStyle).ToInt64()
            : GetWindowLong32(hwnd, GwlExStyle);
    }

    private static void SetWindowExStyle(IntPtr hwnd, long value)
    {
        if (IntPtr.Size == 8)
            SetWindowLongPtr64(hwnd, GwlExStyle, new IntPtr(value));
        else
            SetWindowLong32(hwnd, GwlExStyle, unchecked((int)value));
    }

    public void UpdateTransform(double left, double top, double angleDeg, double scale = 1.0)
    {
        Left = left;
        Top = top;
        StarRotate.Angle = angleDeg;
        StarScale.ScaleX = scale;
        StarScale.ScaleY = scale;
    }
}
