using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("游戏模式开关")]
[assembly: AssemblyDescription("自动识别本地普通代理与远程软件并提供可恢复的一键正规退出")]
[assembly: AssemblyProduct("GameModeSwitch")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace GameModeSwitchApp
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == "--service-op")
            {
                return SafeServiceController.RunHelperCommand(args);
            }

            // Must run before the first window. Without it Windows scales the interface as a blurry bitmap.
            try { SetProcessDPIAware(); }
            catch (Exception) { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += OnThreadException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            bool createdNew;
            using (Mutex instance = new Mutex(false, @"Local\GameModeSwitch_DesktopApp_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("游戏模式开关已经在运行中，请在任务栏查看。", "游戏模式开关");
                    return 0;
                }
                using (MainForm form = new MainForm())
                {
                    Application.Run(form);
                }
            }
            return 0;
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            MessageBox.Show(
                "界面操作发生异常：\n" + e.Exception.Message,
                "游戏模式开关 - 错误",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            string msg = ex != null ? ex.Message : "未知错误";
            MessageBox.Show(
                "程序发生未处理异常：\n" + msg,
                "游戏模式开关 - 错误",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

}
