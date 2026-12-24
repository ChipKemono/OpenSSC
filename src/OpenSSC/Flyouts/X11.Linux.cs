using System.Runtime.InteropServices;

namespace OpenSSC.Flyouts;

/// <summary>
/// A few Xlib calls on windows Avalonia has created. They go over a connection of their own, as
/// Avalonia's isn't public; X11 lets any program change these things. Use on the UI thread.
/// </summary>
internal static partial class X11
{
    private const string Xlib = "libX11.so.6";
    private const string Xext = "libXext.so.6";
    private const nint AtomType = 4; // XA_ATOM
    private const nint WindowType = 33; // XA_WINDOW

    private static readonly nint Display = XOpenDisplay(null);

    public static void SetWindowType(nint window, string type)
    {
        if (Display == 0) return;
        nint value = XInternAtom(Display, type, onlyIfExists: false);
        const int replace = 0;
        _ = XChangeProperty(Display, window, XInternAtom(Display, "_NET_WM_WINDOW_TYPE", onlyIfExists: false), AtomType, 32, replace, in value, 1);
        _ = XFlush(Display);
    }

    /// <summary>Gives the window an empty input area, so clicks land on what is below it.</summary>
    public static void PassInputThrough(nint window)
    {
        if (Display == 0) return;
        const int inputShape = 2, set = 0, unsorted = 0;
        XShapeCombineRectangles(Display, window, inputShape, 0, 0, 0, 0, set, unsorted);
        _ = XFlush(Display);
    }

    public static void Raise(nint window)
    {
        if (Display == 0) return;
        _ = XRaiseWindow(Display, window);
        _ = XFlush(Display);
    }

    public static (int X, int Y)? ActiveWindowCentre(nint except)
    {
        if (Display == 0) return null;
        nint root = XDefaultRootWindow(Display);
        int status = XGetWindowProperty(Display, root, XInternAtom(Display, "_NET_ACTIVE_WINDOW", onlyIfExists: false), 0, 1, delete: false, WindowType,
            out _, out int format, out nint count, out _, out nint data);
        if (status != 0 || data == 0) return null;
        nint active = count > 0 && format == 32 ? Marshal.ReadIntPtr(data) : 0;
        _ = XFree(data);
        if (active == 0 || active == except) return null;
        if (XGetGeometry(Display, active, out _, out _, out _, out uint width, out uint height, out _, out _) == 0) return null;
        return XTranslateCoordinates(Display, active, root, (int)width / 2, (int)height / 2, out int x, out int y, out _) != 0 ? (x, y) : null;
    }

    [LibraryImport(Xlib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XOpenDisplay(string? name);

    [LibraryImport(Xlib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint display, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    /// <remarks>Values of format 32 are passed as C longs, whatever the name says.</remarks>
    [LibraryImport(Xlib)]
    private static partial int XChangeProperty(nint display, nint window, nint property, nint type, int format, int mode, in nint data, int count);

    [LibraryImport(Xlib)]
    private static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length,
        [MarshalAs(UnmanagedType.Bool)] bool delete, nint type, out nint actualType, out int format, out nint count, out nint left, out nint data);

    [LibraryImport(Xlib)]
    private static partial int XGetGeometry(nint display, nint window, out nint root, out int x, out int y, out uint width, out uint height, out uint border, out uint depth);

    [LibraryImport(Xlib)]
    private static partial int XTranslateCoordinates(nint display, nint from, nint to, int x, int y, out int toX, out int toY, out nint child);

    [LibraryImport(Xlib)]
    private static partial nint XDefaultRootWindow(nint display);

    [LibraryImport(Xlib)]
    private static partial int XRaiseWindow(nint display, nint window);

    [LibraryImport(Xlib)]
    private static partial int XFree(nint data);

    [LibraryImport(Xlib)]
    private static partial int XFlush(nint display);

    [LibraryImport(Xext)]
    private static partial void XShapeCombineRectangles(nint display, nint window, int kind, int x, int y, nint rectangles, int count, int operation, int ordering);
}
