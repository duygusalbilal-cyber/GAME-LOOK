using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using KeyLoop.Core;
using KeyLoop.UI;

[assembly: System.Reflection.AssemblyTitle("KeyLoop Stüdyo")]
[assembly: System.Reflection.AssemblyProduct("KeyLoop Stüdyo")]
[assembly: System.Reflection.AssemblyDescription("GameLoop × PUBG Mobile tuş atama yöneticisi")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace KeyLoop
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Gelişmiş: --config-dir <klasör> ile GameLoop tuş klasörü elle verilebilir (test / taşınmış kurulum).
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--config-dir") GameLoopEnv.OverrideConfigDir = args[i + 1];
            var env = Environment.GetEnvironmentVariable("KEYLOOP_CONFIG_DIR");
            if (!string.IsNullOrEmpty(env)) GameLoopEnv.OverrideConfigDir = env;

            bool created;
            using (var mutex = new Mutex(true, "KeyLoopStudio_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("KeyLoop Stüdyo zaten açık.", "KeyLoop Stüdyo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Report(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception);
                Application.Run(new MainForm());
            }
            return 0;
        }

        static void Report(Exception ex)
        {
            if (ex == null) return;
            try { File.AppendAllText(Path.Combine(AppSettings.Folder, "hata.txt"), DateTime.Now + "\r\n" + ex + "\r\n\r\n"); } catch { }
            try { MessageDialog.Error(null, "Beklenmeyen hata", "Bir hata oluştu ama GameLoop dosyanıza yarım bir şey yazılmadı (yazma işlemi yedekle korunur). Ayrıntılar hata.txt dosyasına kaydedildi.", ex.Message); }
            catch { MessageBox.Show(ex.Message, "Hata"); }
        }
    }
}
