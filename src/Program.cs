using System;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace DouyinPlayback
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                string sid = identity.User.Value;
                bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
                if (args.Contains("--upgrade") && (args.Length < 2 || args[0] != "--upgrade" || !elevated || args[1] != sid))
                {
                    MessageBox.Show("請使用同一個 Windows 帳戶核准管理員權限。\nApprove elevation with the same Windows account.",
                        "Douyin Playback", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
                string instance = @"Local\DouyinPlaybackHelper-" + sid;
                using (var mutex = new Mutex(false, instance))
                using (var foreground = new EventWaitHandle(false, EventResetMode.AutoReset, instance + "-show"))
                {
                    bool held;
                    try { held = mutex.WaitOne(args.Contains("--upgrade") ? 15000 : 0); }
                    catch (AbandonedMutexException) { held = true; }
                    if (!held)
                    {
                        if (!args.Contains("--background")) foreground.Set();
                        return 0;
                    }
                    try
                    {
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        using (var window = new MainWindow(elevated, sid, foreground, args.Contains("--monitor-only")))
                        {
                            if (!args.Contains("--background"))
                                Application.Run(window);
                            else
                                using (var context = new ApplicationContext())
                                {
                                    window.FormClosed += (sender, eventArgs) => context.ExitThread();
                                    window.RunInBackground();
                                    Application.Run(context);
                                }
                        }
                        return 0;
                    }
                    catch (Exception error)
                    {
                        MessageBox.Show(error.Message, "Douyin Playback", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return 1;
                    }
                    finally { mutex.ReleaseMutex(); }
                }
            }
        }
    }
}
