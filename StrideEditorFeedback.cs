#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Stride.Core.Diagnostics;

namespace StrideMcpPlugin.Editor;

/// <summary>Lets the assistant see what happened: editor log, a screenshot, and the running game.</summary>
internal static class StrideEditorFeedback
{
    private const int LogCapacity = 1000;
    private const int MaximumImageWidth = 1600;

    private static readonly Queue<(DateTime Time, LogMessageType Level, string Module, string Text)> Log = new();
    private static Process? _game;

    public static void StartCapture() => GlobalLogger.GlobalMessageLogged += Capture;

    public static void Shutdown()
    {
        GlobalLogger.GlobalMessageLogged -= Capture;
        StopGame();
    }

    private static void Capture(ILogMessage message)
    {
        string text = message.ToString() ?? string.Empty;
        // The bridge's own traffic would drown out everything else.
        if (text.Contains("bridge request", StringComparison.OrdinalIgnoreCase))
            return;
        Append(message.Type, message.Module ?? string.Empty, text);
    }

    private static void Append(LogMessageType level, string module, string text)
    {
        lock (Log)
        {
            Log.Enqueue((DateTime.Now, level, module, text));
            while (Log.Count > LogCapacity)
                Log.Dequeue();
        }
    }

    public static object ReadLogs(int limit, string? minimumLevel)
    {
        LogMessageType minimum = string.IsNullOrWhiteSpace(minimumLevel)
            ? LogMessageType.Info
            : Enum.Parse<LogMessageType>(minimumLevel, ignoreCase: true);
        lock (Log)
        {
            var entries = Log.Where(entry => entry.Level >= minimum)
                .TakeLast(Math.Clamp(limit, 1, LogCapacity))
                .Select(entry => new { time = entry.Time.ToString("HH:mm:ss"), level = entry.Level.ToString(), module = entry.Module, message = entry.Text })
                .ToArray();
            return new { count = entries.Length, entries };
        }
    }

    public static object CaptureScreenshot()
    {
        Window window = Application.Current.Windows.OfType<Window>().FirstOrDefault(item => item.IsActive)
            ?? Application.Current.MainWindow
            ?? throw new InvalidOperationException("Game Studio has no window to capture.");
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out Rect32 rect))
            throw new InvalidOperationException("Could not read the Game Studio window position.");
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;

        // Copy from the screen: WPF rendering cannot see the Direct3D scene viewport.
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            IntPtr previous = SelectObject(memory, bitmap);
            bool copied = BitBlt(memory, 0, 0, width, height, screen, rect.Left, rect.Top, 0x00CC0020);
            SelectObject(memory, previous);
            if (!copied)
                throw new InvalidOperationException("Windows refused the screen capture.");

            BitmapSource image = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            if (width > MaximumImageWidth)
            {
                double scale = (double)MaximumImageWidth / width;
                image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return new { width = image.PixelWidth, height = image.PixelHeight, png = Convert.ToBase64String(stream.ToArray()) };
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public static object RunGame(string executable)
    {
        if (_game is { HasExited: false })
            throw new InvalidOperationException("The game is already running. Call stop_game first.");
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) Append(LogMessageType.Info, "Game", e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) Append(LogMessageType.Error, "Game", e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _game = process;
        return new { running = true, processId = process.Id, executable };
    }

    public static object StopGame()
    {
        if (_game is null)
            return new { stopped = false, reason = "No game was started by this plugin." };
        bool wasRunning = !_game.HasExited;
        if (wasRunning)
        {
            _game.Kill(entireProcessTree: true);
            _game.WaitForExit(5000);
        }
        int? exitCode = _game.HasExited ? _game.ExitCode : null;
        _game.Dispose();
        _game = null;
        return new { stopped = wasRunning, exitCode };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32 { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr context);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr context);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr context, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr context, IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, int operation);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr context);
}
