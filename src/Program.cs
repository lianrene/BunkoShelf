using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BunkoShelf
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;

            bool verifyCapture = args != null && args.Length >= 2 && string.Equals(args[0], "--verify-capture", StringComparison.OrdinalIgnoreCase);
            List<string> startupEpubs = new List<string>();
            if (!verifyCapture && args != null)
            {
                foreach (string a in args)
                {
                    if (!string.IsNullOrEmpty(a) && BookImporter.IsSupportedFile(a) && File.Exists(a))
                    {
                        startupEpubs.Add(a);
                    }
                }
            }

            MainWindow win = new MainWindow(startupEpubs);

            if (verifyCapture)
            {
                string outDir = args[1];
                Directory.CreateDirectory(outDir);
                win.Loaded += delegate
                {
                    win.RunAutomatedVisualCheck(outDir, delegate { app.Shutdown(); });
                };
            }

            app.Run(win);

            if (PdfBookParser.WasUsed)
            {
                // Workaround for known Windows.Data.Pdf.dll DLL_PROCESS_DETACH loader-lock hang
                // in .NET Framework 4.8 STA apps. All windows are closed and library.json is already saved.
                TerminateProcess(GetCurrentProcess(), 0);
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        public static void SaveVisualPng(Visual visual, int width, int height, string filePath)
        {
            RenderTargetBitmap rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            {
                enc.Save(fs);
            }
        }
    }
}
