using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;

namespace KbSkin
{
    internal static class Program
    {

        private static Mutex mutex;
        private static EventWaitHandle showEvent;

        [STAThread]
        private static void Main(string[] args)
        {
            Log("main start");
            string shot = null;
            string configure = null;
            bool startHidden = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                {
                    startHidden = true;
                }
                else if (string.Equals(a, "--shot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    shot = args[++i];
                }
                else if (a.StartsWith("--configure-autostart=", StringComparison.OrdinalIgnoreCase))
                {
                    configure = a;
                }
            }

            try
            {
                Original.Loaded = LoadKernel();
            }
            catch (Exception ex)
            {
                Fail("无法载入程序组件：" + ex.Message);
                return;
            }

#if AUTOCLOSE
            int autoclose = 0;
            string liveShot = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--autoclose=", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(args[i].Substring(12), out autoclose);
                if (args[i].StartsWith("--live-shot=", StringComparison.OrdinalIgnoreCase))
                    liveShot = args[i].Substring(12);
            }
#endif

            if (configure != null)
            {
                RunConfigure(configure, args);
                return;
            }

#if AUTOCLOSE
            string suffix = Environment.GetEnvironmentVariable("KBSKIN_INSTANCE");
            if (string.IsNullOrEmpty(suffix)) suffix = System.Diagnostics.Process.GetCurrentProcess().Id.ToString();
            string mutexName = "MechrevoKeyboardLighting.ITE8291.test-" + suffix;
#else
            string mutexName = "MechrevoKeyboardLighting.ITE8291";
#endif
#if AUTOCLOSE
            string showEventName = "MechrevoKeyboardLighting.ShowWindow.test-" + suffix;
#else
            const string showEventName = "MechrevoKeyboardLighting.ShowWindow.v1";
#endif
            bool created;
            mutex = new Mutex(true, mutexName, out created);
            if (!created)
            {
                // Already running: ask the first instance to bring its window up, then exit.
                bool signaled = false;
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(showEventName))
                    {
                        ev.Set();
                        signaled = true;
                    }
                }
                catch { }

                if (!signaled)
                {
                    MessageBox.Show("键盘灯效工具已经在运行。", "键盘灯效",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Fail(e.Exception.ToString()); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Fail(Convert.ToString(e.ExceptionObject)); };

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                TryRefreshAutostart();
                Native.TimeBeginPeriod(1);

                Host host = new Host(startHidden);
                if (shot != null)
                {
                    host.SaveShot(shot);
                    return;
                }

                try
                {
                    bool evCreated;
                    showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, showEventName, out evCreated);
                    Thread showThread = new Thread(delegate()
                    {
                        while (true)
                        {
                            try
                            {
                                showEvent.WaitOne();
                                Form f = host.Form;
                                if (f == null || f.IsDisposed) return;
                                f.BeginInvoke((MethodInvoker)delegate { host.ShowFromTray(); });
                            }
                            catch { return; }
                        }
                    });
                    showThread.IsBackground = true;
                    showThread.Start();
                }
                catch { }
#if AUTOCLOSE
                if (liveShot != null)
                {
                    SuppressFirstRun(host.Form);
                    System.Windows.Forms.Timer capTimer = new System.Windows.Forms.Timer();
                    capTimer.Interval = 2500;
                    capTimer.Tick += delegate
                    {
                        capTimer.Stop();
                        CaptureSelf(host.Form, liveShot);
                        Environment.Exit(0);
                    };
                    capTimer.Start();
                }
                if (autoclose > 0)
                {
                    System.Windows.Forms.Timer auto = new System.Windows.Forms.Timer();
                    auto.Interval = autoclose;
                    auto.Tick += delegate { auto.Stop(); Environment.Exit(0); };
                    auto.Start();
                }
#endif
                Application.Run(host.Form);
            }
            catch (Exception ex)
            {
                Fail(ex.ToString());
            }
            finally
            {
                Native.TimeEndPeriod(1);
                try { mutex.ReleaseMutex(); } catch { }
                if (showEvent != null) { try { showEvent.Close(); } catch { } }
            }
        }

        /// <summary>
        /// Single-file build: the kernel is embedded as a resource.
        /// Two-file build: the kernel is a normal sibling assembly (MechrevoKeyboardLighting.dll)
        /// and is loaded with Assembly.LoadFrom, i.e. as a regular file dependency.
        /// </summary>
        private static Assembly LoadKernel()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("KbSkin.Original.dll"))
            {
                if (s != null)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[81920];
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                        return Assembly.Load(ms.ToArray());
                    }
                }
            }

            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string file = Path.Combine(dir, "MechrevoKeyboardLighting.dll");
            if (!File.Exists(file))
                throw new FileNotFoundException(
                    "缺少 MechrevoKeyboardLighting.dll。请把它和本程序放在同一个文件夹里。", file);
            return Assembly.UnsafeLoadFrom(file);
        }

        private static Assembly LoadOriginalAssembly()
        {
            return Original.Loaded;
        }

#if AUTOCLOSE
        private static void SuppressFirstRun(Form form)
        {
            try
            {
                Type t = form.GetType();
                FieldInfo f1 = t.GetField("takeoverNoticeShown", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo f2 = t.GetField("seamlessWarningShown", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f1 != null) f1.SetValue(form, true);
                if (f2 != null) f2.SetValue(form, true);
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        private static void CaptureSelf(Form form, string path)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        PrintWindow(form.Handle, hdc, 2);
                        g.ReleaseHdc(hdc);
                    }
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                File.AppendAllText(path + ".log", "captured " + form.Width + "x" + form.Height + "\r\n");
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(path + ".log", "capture fail: " + ex.Message + "\r\n"); } catch { }
            }
        }
#endif

        private static void TryRefreshAutostart()
        {
            try
            {
                Assembly asm = LoadOriginalAssembly();
                Type t = asm.GetType("MechrevoKeyboardLighting.AutoStartManager");
                if (t == null) return;
                MethodInfo m = t.GetMethod("RefreshEnabledRegistration",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) m.Invoke(null, null);
            }
            catch { }
        }

        internal static bool RepairAutoStart(int delay, out string error)
        {
            error = string.Empty;
            try
            {
                Assembly asm = LoadOriginalAssembly();
                Type t = asm.GetType("MechrevoKeyboardLighting.AutoStartManager", true);

                MethodInfo normalize = t.GetMethod("NormalizeDelaySeconds",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (normalize != null)
                    delay = (int)normalize.Invoke(null, new object[] { delay });

                MethodInfo configure = t.GetMethod("ConfigureElevated",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (configure == null)
                {
                    error = "程序组件中没有找到 ConfigureElevated。";
                    return false;
                }

                object[] args = new object[] { true, delay, null };
                bool ok = (bool)configure.Invoke(null, args);
                error = args[2] as string;
                return ok;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void RunConfigure(string arg, string[] args)
        {
            bool enable = arg.EndsWith("=enable", StringComparison.OrdinalIgnoreCase);
            bool disable = arg.EndsWith("=disable", StringComparison.OrdinalIgnoreCase);
            int delay = 30;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith("--autostart-delay=", StringComparison.OrdinalIgnoreCase))
                {
                    int parsed;
                    if (int.TryParse(args[i].Substring("--autostart-delay=".Length), out parsed)) delay = parsed;
                }
            }

            string error = string.Empty;
            bool ok = false;

            if (enable || disable)
            {
                try
                {
                    Assembly asm = LoadOriginalAssembly();
                    Type t = asm.GetType("MechrevoKeyboardLighting.AutoStartManager", true);
                    MethodInfo normalize = t.GetMethod("NormalizeDelaySeconds",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (normalize != null) delay = (int)normalize.Invoke(null, new object[] { delay });

                    MethodInfo configureElevated = t.GetMethod("ConfigureElevated",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    object[] cargs = new object[] { enable, delay, null };
                    ok = (bool)configureElevated.Invoke(null, cargs);
                    error = cargs[2] as string;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    ok = false;
                }
            }

            if (!ok && !string.IsNullOrEmpty(error))
            {
                MessageBox.Show("更新管理员开机启动失败：" + error, "键盘灯效",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            Environment.ExitCode = ok ? 0 : 1;
        }

        private static void Log(string text)
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "kbskin.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + "\r\n");
            }
            catch { }
        }

        private static void Fail(string text)
        {
            Log("FAIL " + text);
            Console.WriteLine("FAIL: " + text);
            try
            {
                string path = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "error.log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + text + "\r\n\r\n");
            }
            catch { }
            try
            {
                MessageBox.Show(text, "键盘灯效", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
