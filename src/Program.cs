using System;
using System.Collections.Generic;
using System.IO;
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
                    if (!string.IsNullOrEmpty(a) && a.EndsWith(".epub", StringComparison.OrdinalIgnoreCase) && File.Exists(a))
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
        }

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
