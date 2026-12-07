using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace SchoolTunnel
{
    public class TunnelManager
    {
        public const int PhpPort = 8080;
        public static readonly string LocalUrl = "http://127.0.0.1:" + PhpPort;
        public const string CfProto = "http2";

        public string BaseDir { get; private set; }
        public string PhpExe { get; private set; }
        public string AppDir { get; private set; }
        public string EnvFile { get; private set; }
        public string SparkFile { get; private set; }
        public string StateDir { get; private set; }
        public string PhpPidFile { get; private set; }
        public string TunnelPidFile { get; private set; }
        public string TunnelUrlFile { get; private set; }
        public string EnvBackup { get; private set; }
        public string OrigLineFile { get; private set; }
        public string CloudflaredExe { get; private set; }

        public bool Running { get; private set; }
        public string TunnelUrl { get; private set; }

        private Process _phpProc;
        private Process _tunnelProc;
        private readonly Action<string, string> _callback;

        public TunnelManager(Action<string, string> callback)
        {
            _callback = callback;
            InitPaths();
        }

        private void InitPaths()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            string initialBase = exeDir;
            if (!Directory.Exists(System.IO.Path.Combine(exeDir, "php")) ||
                !Directory.Exists(System.IO.Path.Combine(exeDir, "wwwroot")))
            {
                var parent = Directory.GetParent(exeDir);
                if (parent != null) initialBase = parent.FullName;
            }

            BaseDir = FindEraporRoot(initialBase) ?? initialBase;
            PhpExe = System.IO.Path.Combine(BaseDir, "php", "php.exe");
            AppDir = System.IO.Path.Combine(BaseDir, "wwwroot");
            EnvFile = System.IO.Path.Combine(AppDir, ".env");
            SparkFile = System.IO.Path.Combine(AppDir, "spark");
            StateDir = System.IO.Path.Combine(BaseDir, "tunnel-state");
            Directory.CreateDirectory(StateDir);
            PhpPidFile = System.IO.Path.Combine(StateDir, "php.pid");
            TunnelPidFile = System.IO.Path.Combine(StateDir, "tunnel.pid");
            TunnelUrlFile = System.IO.Path.Combine(StateDir, "tunnel.url");
            EnvBackup = System.IO.Path.Combine(StateDir, ".env.bak");
            OrigLineFile = System.IO.Path.Combine(StateDir, "env-baseurl-line.orig");

            string cfDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SchoolTunnel");
            Directory.CreateDirectory(cfDir);
            CloudflaredExe = System.IO.Path.Combine(cfDir, "cloudflared.exe");
            ExtractCloudflared();
        }

        private void ExtractCloudflared()
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream("cloudflared.exe.lzma"))
            {
                if (stream == null)
                {
                    string local = System.IO.Path.Combine(BaseDir, "cloudflared.exe");
                    if (File.Exists(local)) CloudflaredExe = local;
                    return;
                }
                byte[] header = new byte[13];
                if (stream.Read(header, 0, 13) == 13)
                {
                    long expectedSize = BitConverter.ToInt64(header, 5);
                    if (File.Exists(CloudflaredExe) && new FileInfo(CloudflaredExe).Length == expectedSize)
                        return;
                }
                stream.Position = 0;
                byte[] bytes = LzmaHelper.Decompress(stream);
                File.WriteAllBytes(CloudflaredExe, bytes);
            }
        }

        private static string FindEraporRoot(string initialBase)
        {
            var candidates = new List<string>();
            try
            {
                foreach (var dir in Directory.GetDirectories("C:\\"))
                {
                    string name = System.IO.Path.GetFileName(dir).ToLowerInvariant();
                    if (name.Contains("erapor") || name.Contains("e-rapor") || name.Contains("rapor") || name.Contains("e_rapor"))
                        candidates.Add(dir);
                }
            }
            catch { }

            candidates.Add(initialBase);
            var parent = Directory.GetParent(initialBase);
            if (parent != null) candidates.Add(parent.FullName);
            candidates.AddRange(new[]
            {
                @"C:\e-rapor", @"C:\erapor", @"C:\e_rapor",
                @"C:\Program Files\e-rapor", @"C:\Program Files (x86)\e-rapor",
                @"C:\xampp\htdocs\e-rapor", @"C:\xampp\htdocs\erapor",
                @"C:\laragon\www\e-rapor", @"C:\laragon\www\erapor"
            });

            foreach (var c in candidates)
            {
                if (File.Exists(System.IO.Path.Combine(c, "php", "php.exe")) &&
                    File.Exists(System.IO.Path.Combine(c, "wwwroot", "spark")) &&
                    File.Exists(System.IO.Path.Combine(c, "wwwroot", ".env")))
                {
                    return c;
                }
            }
            return null;
        }

        private void Log(string level, string msg)
        {
            if (_callback != null) _callback(level, msg);
        }

        private bool CheckPrereqs()
        {
            var missing = new List<string>();
            if (!File.Exists(PhpExe)) missing.Add("PHP: " + PhpExe);
            if (!File.Exists(SparkFile)) missing.Add("spark: " + SparkFile);
            if (!File.Exists(EnvFile)) missing.Add(".env: " + EnvFile);
            if (!File.Exists(CloudflaredExe)) missing.Add("cloudflared: " + CloudflaredExe);

            if (missing.Count > 0)
            {
                Log("error", "Komponen hilang: " + missing[0]);
                return false;
            }
            Log("ok", "Semua komponen siap");
            return true;
        }

        private bool WriteEnvBaseUrl(string url)
        {
            string raw = File.ReadAllText(EnvFile, Encoding.UTF8);
            var lines = SplitLinesKeepEnds(raw);
            string origLine = null;
            var newLines = new List<string>();
            bool found = false;

            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("app.baseURL") || trimmed.StartsWith("#app.baseURL"))
                {
                    if (!found)
                    {
                        origLine = line;
                        newLines.Add("app.baseURL = '" + url + "/'\n");
                        found = true;
                    }
                }
                else
                {
                    newLines.Add(line);
                }
            }

            if (!found)
            {
                newLines.Add("\napp.baseURL = '" + url + "/'\n");
                origLine = "#app.baseURL = 'http://localhost:8080/'\n";
            }

            File.WriteAllText(OrigLineFile, origLine, new UTF8Encoding(false));
            File.Copy(EnvFile, EnvBackup, true);
            File.WriteAllText(EnvFile, string.Join("", newLines), new UTF8Encoding(false));
            Log("ok", ".env -> app.baseURL = '" + url + "/'");
            return true;
        }

        private void RestoreEnv()
        {
            if (File.Exists(EnvBackup))
            {
                File.Copy(EnvBackup, EnvFile, true);
                TryDelete(EnvBackup);
                TryDelete(OrigLineFile);
                Log("ok", ".env dipulihkan dari backup (byte-identik)");
                return;
            }

            if (File.Exists(OrigLineFile) && File.Exists(EnvFile))
            {
                string origLine = File.ReadAllText(OrigLineFile, Encoding.UTF8);
                var lines = SplitLinesKeepEnds(File.ReadAllText(EnvFile, Encoding.UTF8));
                var newLines = new List<string>();
                bool replaced = false;
                foreach (var line in lines)
                {
                    if (!replaced && line.Contains("trycloudflare") && line.Trim().StartsWith("app.baseURL"))
                    {
                        newLines.Add(origLine);
                        replaced = true;
                    }
                    else
                    {
                        newLines.Add(line);
                    }
                }
                if (replaced)
                {
                    File.WriteAllText(EnvFile, string.Join("", newLines), new UTF8Encoding(false));
                    Log("ok", ".env dipulihkan ke baris asli");
                }
                TryDelete(OrigLineFile);
                return;
            }

            Log("ok", ".env dipulihkan");
        }

        private static List<string> SplitLinesKeepEnds(string text)
        {
            var list = new List<string>();
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n')
                {
                    list.Add(text.Substring(start, i - start + 1));
                    start = i + 1;
                }
            }
            if (start < text.Length) list.Add(text.Substring(start));
            return list;
        }

        private static bool IsPortListening(int port)
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var ar = client.BeginConnect("127.0.0.1", port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(TimeSpan.FromMilliseconds(300));
                    if (!ok) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch { return false; }
        }

        private string StartTunnel()
        {
            Log("info", "Start cloudflared...");
            var psi = new ProcessStartInfo
            {
                FileName = CloudflaredExe,
                Arguments = "tunnel --url " + LocalUrl + " --no-autoupdate --protocol " + CfProto,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            string foundUrl = null;
            var rx = new Regex(@"(https://[a-z0-9-]+\.trycloudflare\.com)", RegexOptions.IgnoreCase);
            var urlReady = new ManualResetEvent(false);

            _tunnelProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _tunnelProc.OutputDataReceived += (s, e) => { };
            _tunnelProc.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null || foundUrl != null) return;
                if (e.Data.Contains("trycloudflare.com"))
                {
                    var m = rx.Match(e.Data);
                    if (m.Success)
                    {
                        foundUrl = m.Groups[1].Value;
                        urlReady.Set();
                    }
                }
            };

            if (!_tunnelProc.Start()) return null;
            _tunnelProc.BeginOutputReadLine();
            _tunnelProc.BeginErrorReadLine();
            File.WriteAllText(TunnelPidFile, _tunnelProc.Id.ToString());

            if (urlReady.WaitOne(TimeSpan.FromSeconds(40)) && !string.IsNullOrEmpty(foundUrl))
            {
                TunnelUrl = foundUrl;
                File.WriteAllText(TunnelUrlFile, foundUrl);
                Log("ok", "URL tunnel: " + foundUrl);
                return foundUrl;
            }

            Log("error", "URL tunnel tidak muncul");
            StopTunnel();
            return null;
        }

        private bool StartPhp()
        {
            if (IsPortListening(PhpPort))
            {
                Log("ok", "Aplikasi jalan di " + LocalUrl);
                return true;
            }

            var psi = new ProcessStartInfo
            {
                FileName = PhpExe,
                Arguments = "spark serve --host 127.0.0.1 --port " + PhpPort,
                WorkingDirectory = AppDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            var errBuf = new StringBuilder();
            _phpProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _phpProc.OutputDataReceived += (s, e) => { };
            _phpProc.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data) && errBuf.Length < 400)
                    errBuf.AppendLine(e.Data);
            };

            if (!_phpProc.Start())
            {
                Log("error", "Gagal start PHP");
                return false;
            }
            _phpProc.BeginOutputReadLine();
            _phpProc.BeginErrorReadLine();

            File.WriteAllText(PhpPidFile, _phpProc.Id.ToString());
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(500);
                if (IsPortListening(PhpPort))
                {
                    Log("ok", "Aplikasi jalan (PID " + _phpProc.Id + ") di " + LocalUrl);
                    return true;
                }
                if (_phpProc.HasExited) break;
            }

            Log("error", "PHP gagal start: " + errBuf.ToString().Trim());
            StopPhp();
            return false;
        }

        private void StopTunnel()
        {
            KillPidFile(TunnelPidFile);
            RunHidden("taskkill", "/IM cloudflared.exe /F");
            TryDelete(TunnelUrlFile);
        }

        private void StopPhp()
        {
            KillPidFile(PhpPidFile);
            RunHidden("cmd.exe", "/c for /f \"tokens=5\" %a in ('netstat -ano ^| findstr :" + PhpPort + " ^| findstr LISTENING') do taskkill /PID %a /F");
        }

        private static void KillPidFile(string pidFile)
        {
            if (!File.Exists(pidFile)) return;
            try
            {
                string txt = File.ReadAllText(pidFile).Trim();
                int pid;
                if (int.TryParse(txt, out pid))
                    RunHidden("taskkill", "/PID " + pid + " /T /F");
            }
            catch { }
            TryDelete(pidFile);
        }

        private static void RunHidden(string file, string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo
                {
                    FileName = file,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (p != null) p.WaitForExit(3000);
            }
            catch { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        public Tuple<bool, string> StartAll()
        {
            if (Running) return Tuple.Create(false, "Sudah berjalan");
            if (!CheckPrereqs()) return Tuple.Create(false, "Prasyarat tidak lengkap");

            Log("info", "Memulai SchoolTunnel...");
            string url = StartTunnel();
            if (string.IsNullOrEmpty(url)) return Tuple.Create(false, "Gagal start tunnel");

            if (!WriteEnvBaseUrl(url))
            {
                StopTunnel();
                return Tuple.Create(false, "Gagal tulis .env");
            }

            if (!StartPhp())
            {
                StopTunnel();
                RestoreEnv();
                return Tuple.Create(false, "Gagal start PHP");
            }

            Running = true;
            return Tuple.Create(true, url);
        }

        public Tuple<bool, string> StopAll()
        {
            Log("info", "Menghentikan...");
            StopTunnel();
            StopPhp();
            RestoreEnv();
            Running = false;
            TunnelUrl = null;
            return Tuple.Create(true, "Berhenti");
        }
    }

    public class MainWindow : Window
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly TunnelManager _manager;
        private string _state = "ready"; // ready | connecting | active | stopping | error
        private bool _copiedVisible = false;
        private int _copyToken = 0;        // invalidates pending "copied" restore callbacks
        private string _subText = string.Empty; // subtitle of the current state

        private const string CopiedNotice = "✓ URL disalin ke clipboard";
        private static readonly SolidColorBrush SubBrush = new SolidColorBrush(Color.FromRgb(186, 200, 222));
        private static readonly SolidColorBrush CopiedBrush = new SolidColorBrush(Color.FromRgb(134, 239, 172));

        // UI Elements updated on state transitions
        private Ellipse _shieldBadgeBg;
        private Border _statusCard;
        private Line _lineLeft;
        private Line _lineRight;
        private Grid _statusIconContainer;
        private TextBlock _statusTitle;
        private TextBlock _statusSub;
        private Border _urlPill;
        private TextBlock _urlText;
        private Button _actionBtn;
        private Border _btnChrome;
        private System.Windows.Shapes.Path _btnIcon;
        private TextBlock _btnLabel;

        public MainWindow()
        {
            Title = "Tunnel E-Rapor SD";
            Width = 360;
            Height = 448;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(6, 13, 36));
            FontFamily = new FontFamily("Segoe UI");

            try
            {
                var resInfo = Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
                if (resInfo != null && resInfo.Stream != null) Icon = BitmapFrame.Create(resInfo.Stream);
            }
            catch
            {
                try
                {
                    string icoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ico", "app.ico");
                    if (File.Exists(icoPath)) Icon = BitmapFrame.Create(new Uri(icoPath));
                }
                catch { }
            }

            SourceInitialized += (s, e) => EnableDarkTitleBar();
            Closing += OnWindowClosing;

            _manager = new TunnelManager(OnLog);
            BuildVisualTree();
            ApplyState("ready", "Siap", "Klik tombol untuk memulai tunnel");
        }

        private void EnableDarkTitleBar()
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int val = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref val, sizeof(int));
            }
            catch { }
        }

        private void BuildVisualTree()
        {
            var root = new Grid();

            // Deep navy vertical gradient background
            root.Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromRgb(7, 15, 42), 0.0),
                    new GradientStop(Color.FromRgb(9, 22, 58), 0.55),
                    new GradientStop(Color.FromRgb(4, 10, 28), 1.0)
                },
                new Point(0.5, 0),
                new Point(0.5, 1)
            );

            // Ambient glowing background layer (auto-scaled to window size)
            var bgCanvas = new Canvas { Width = 420, Height = 520, IsHitTestVisible = false, ClipToBounds = true };
            var topGlow = new Ellipse
            {
                Width = 310, Height = 250,
                Fill = new SolidColorBrush(Color.FromArgb(46, 29, 78, 216)),
                Effect = new BlurEffect { Radius = 75 }
            };
            Canvas.SetLeft(topGlow, 200);
            Canvas.SetTop(topGlow, -50);
            bgCanvas.Children.Add(topGlow);

            var botGlow = new Ellipse
            {
                Width = 460, Height = 170,
                Fill = new SolidColorBrush(Color.FromArgb(46, 37, 99, 235)),
                Effect = new BlurEffect { Radius = 70 }
            };
            Canvas.SetLeft(botGlow, -20);
            Canvas.SetTop(botGlow, 420);
            bgCanvas.Children.Add(botGlow);

            // Bottom subtle wave & tech brackets
            var wavePath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,468 Q 210,505 420,472 L 420,520 L 0,520 Z"),
                Fill = new SolidColorBrush(Color.FromArgb(75, 15, 46, 112)),
                Stroke = new SolidColorBrush(Color.FromArgb(70, 56, 189, 248)),
                StrokeThickness = 1.5
            };
            bgCanvas.Children.Add(wavePath);

            var leftBracket = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,502 L 68,502 L 82,520 L 0,520 Z"),
                Fill = new SolidColorBrush(Color.FromArgb(180, 12, 34, 82)),
                Stroke = new SolidColorBrush(Color.FromArgb(170, 37, 99, 235)),
                StrokeThickness = 1.5
            };
            bgCanvas.Children.Add(leftBracket);

            var rightBracket = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 420,502 L 352,502 L 338,520 L 420,520 Z"),
                Fill = new SolidColorBrush(Color.FromArgb(180, 12, 34, 82)),
                Stroke = new SolidColorBrush(Color.FromArgb(170, 37, 99, 235)),
                StrokeThickness = 1.5
            };
            bgCanvas.Children.Add(rightBracket);

            root.Children.Add(new Viewbox { Child = bgCanvas, Stretch = Stretch.Fill, IsHitTestVisible = false });

            // Foreground layout
            var mainStack = new StackPanel { Margin = new Thickness(20, 16, 20, 14) };

            // ===== HEADER =====
            var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 16) };
            header.Children.Add(new Viewbox { Width = 48, Height = 50, Child = BuildShieldLogo() });

            header.Children.Add(new Border
            {
                Width = 1, Height = 42,
                Background = new SolidColorBrush(Color.FromArgb(150, 71, 105, 168)),
                Margin = new Thickness(12, 2, 12, 2)
            });

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = "Tunnel ",
                FontSize = 19, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252))
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = "E-Rapor SD",
                FontSize = 19, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248))
            });
            titleStack.Children.Add(titleRow);

            var verPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 4, 0, 0),
                Padding = new Thickness(10, 2, 10, 2),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(230, 18, 34, 72)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(180, 56, 88, 148)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = "v1.4.0",
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225))
                }
            };
            titleStack.Children.Add(verPill);
            header.Children.Add(titleStack);
            mainStack.Children.Add(header);

            // ===== STATUS CARD =====
            var cardWrapper = new Grid { Margin = new Thickness(0, 6, 0, 16) };
            _statusCard = new Border
            {
                Height = 176,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(16, 16, 16, 14)
            };

            var cardGrid = new Grid();
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Flanking fading lines row
            var lineGrid = new Grid { Margin = new Thickness(4, 16, 4, 0), VerticalAlignment = VerticalAlignment.Top };
            lineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            lineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _lineLeft = new Line { X1 = 0, Y1 = 0, X2 = 120, Y2 = 0, Stretch = Stretch.Fill, StrokeThickness = 1.2 };
            _lineRight = new Line { X1 = 0, Y1 = 0, X2 = 120, Y2 = 0, Stretch = Stretch.Fill, StrokeThickness = 1.2 };
            Grid.SetColumn(_lineLeft, 0);
            Grid.SetColumn(_lineRight, 2);
            lineGrid.Children.Add(_lineLeft);
            lineGrid.Children.Add(_lineRight);
            Grid.SetRow(lineGrid, 0);
            cardGrid.Children.Add(lineGrid);

            // Center title + subtext
            var textStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 32, 0, 0)
            };
            _statusTitle = new TextBlock
            {
                FontSize = 20, FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _statusSub = new TextBlock
            {
                FontSize = 12,
                Foreground = SubBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            textStack.Children.Add(_statusTitle);
            textStack.Children.Add(_statusSub);
            Grid.SetRow(textStack, 1);
            cardGrid.Children.Add(textStack);

            // Embedded URL Pill
            var urlArea = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            _urlPill = new Border
            {
                Visibility = Visibility.Collapsed,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(245, 6, 20, 36)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(220, 28, 78, 96)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Cursor = Cursors.Hand
            };
            var urlGrid = new Grid();
            urlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            urlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            urlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var linkIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 10,13 a 5,5 0 0 0 7.54,0.54 l 3,-3 a 5,5 0 0 0 -7.07,-7.07 l -1.72,1.71 M 14,11 a 5,5 0 0 0 -7.54,-0.54 l -3,3 a 5,5 0 0 0 7.07,7.07 l 1.71,-1.71"),
                Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                StrokeThickness = 2,
                Width = 16, Height = 16, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(linkIcon, 0);
            urlGrid.Children.Add(linkIcon);

            _urlText = new TextBlock
            {
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromRgb(103, 232, 249)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _urlText.MouseLeftButtonUp += (s, e) => { e.Handled = true; CopyUrl(); };
            Grid.SetColumn(_urlText, 1);
            urlGrid.Children.Add(_urlText);

            var openBtn = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(6, 2, 2, 2),
                Cursor = Cursors.Hand,
                ToolTip = "Buka di browser"
            };
            openBtn.Child = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 18,13 v 6 a 2,2 0 0 1 -2,2 H 5 a 2,2 0 0 1 -2,-2 V 8 a 2,2 0 0 1 2,-2 h 6 M 15,3 h 6 v 6 M 10,14 L 21,3"),
                Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                StrokeThickness = 2,
                Width = 14, Height = 14, Stretch = Stretch.Uniform
            };
            openBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (!string.IsNullOrEmpty(_manager.TunnelUrl))
                    Process.Start(new ProcessStartInfo(_manager.TunnelUrl) { UseShellExecute = true });
            };
            Grid.SetColumn(openBtn, 2);
            urlGrid.Children.Add(openBtn);

            _urlPill.Child = urlGrid;
            _urlPill.MouseLeftButtonUp += (s, e) => CopyUrl();
            urlArea.Children.Add(_urlPill);

            Grid.SetRow(urlArea, 2);
            cardGrid.Children.Add(urlArea);

            _statusCard.Child = cardGrid;
            cardWrapper.Children.Add(_statusCard);

            // Floating Status Icon Container
            _statusIconContainer = new Grid
            {
                Width = 48, Height = 48,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };
            cardWrapper.Children.Add(_statusIconContainer);
            mainStack.Children.Add(cardWrapper);

            // ===== ACTION BUTTON =====
            _actionBtn = new Button
            {
                Height = 46,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 0, 14)
            };
            var tpl = new ControlTemplate(typeof(Button));
            var fef = new FrameworkElementFactory(typeof(ContentPresenter));
            tpl.VisualTree = fef;
            _actionBtn.Template = tpl;
            _actionBtn.Click += OnToggleClick;

            _btnChrome = new Border
            {
                Height = 46,
                CornerRadius = new CornerRadius(23),
                BorderThickness = new Thickness(1.2)
            };
            var btnContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _btnIcon = new System.Windows.Shapes.Path
            {
                Fill = Brushes.White,
                Width = 12, Height = 12,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 10, 0)
            };
            _btnLabel = new TextBlock
            {
                FontSize = 14.5, FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            btnContent.Children.Add(_btnIcon);
            btnContent.Children.Add(_btnLabel);
            _btnChrome.Child = btnContent;
            _actionBtn.Content = _btnChrome;
            mainStack.Children.Add(_actionBtn);

            // ===== FOOTER =====
            var footerGrid = new Grid { Margin = new Thickness(6, 2, 6, 0) };
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var fLineL = new Line
            {
                X1 = 0, Y1 = 0, X2 = 100, Y2 = 0, Stretch = Stretch.Fill, StrokeThickness = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Stroke = new LinearGradientBrush(Color.FromArgb(0, 148, 163, 184), Color.FromArgb(140, 148, 163, 184), 0)
            };
            var fLineR = new Line
            {
                X1 = 0, Y1 = 0, X2 = 100, Y2 = 0, Stretch = Stretch.Fill, StrokeThickness = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Stroke = new LinearGradientBrush(Color.FromArgb(140, 148, 163, 184), Color.FromArgb(0, 148, 163, 184), 0)
            };
            Grid.SetColumn(fLineL, 0);
            Grid.SetColumn(fLineR, 2);
            footerGrid.Children.Add(fLineL);
            footerGrid.Children.Add(fLineR);

            var emailStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(12, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            emailStack.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 4,4 h 16 a 2,2 0 0 1 2,2 v 12 a 2,2 0 0 1 -2,2 H 4 a 2,2 0 0 1 -2,-2 V 6 a 2,2 0 0 1 2,-2 z M 22,6 l -10,7 L 2,6"),
                Stroke = new SolidColorBrush(Color.FromRgb(186, 200, 222)),
                StrokeThickness = 1.6,
                Width = 15, Height = 12, Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 1, 8, 0)
            });
            emailStack.Children.Add(new TextBlock
            {
                Text = "arvib@fazriansyah.eu.org",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225))
            });
            Grid.SetColumn(emailStack, 1);
            footerGrid.Children.Add(emailStack);
            mainStack.Children.Add(footerGrid);

            root.Children.Add(mainStack);
            Content = root;
        }

        private Grid BuildShieldLogo()
        {
            var g = new Grid { Width = 62, Height = 64 };
            var shield = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 31,3 L 56,12 L 54,32 C 53,46 31,59 31,59 C 31,59 9,46 8,32 L 6,12 Z"),
                Fill = new LinearGradientBrush(Color.FromRgb(22, 82, 188), Color.FromRgb(12, 42, 108), 90),
                Stroke = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                StrokeThickness = 2,
                Effect = new DropShadowEffect { Color = Color.FromRgb(37, 99, 235), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.7 }
            };
            g.Children.Add(shield);

            var globe = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 31,17 A 12,12 0 1 0 31,41 A 12,12 0 1 0 31,17 M 31,17 C 26,22 26,36 31,41 M 31,17 C 36,22 36,36 31,41 M 19,29 L 43,29 M 21,23 Q 31,26 41,23 M 21,35 Q 31,32 41,35"),
                Stroke = Brushes.White,
                StrokeThickness = 1.7
            };
            g.Children.Add(globe);

            var badge = new Grid { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 2, 4) };
            _shieldBadgeBg = new Ellipse
            {
                Fill = new SolidColorBrush(Color.FromRgb(37, 139, 245)),
                Stroke = new SolidColorBrush(Color.FromRgb(6, 16, 44)),
                StrokeThickness = 2
            };
            badge.Children.Add(_shieldBadgeBg);
            badge.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 5,10 L 8.5,13.5 L 15,6.5"),
                Stroke = Brushes.White,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            g.Children.Add(badge);
            return g;
        }

        private void ApplyState(string state, string title, string sub)
        {
            // Leaving a state cancels any pending "URL disalin" notice.
            if (state != _state)
            {
                _copiedVisible = false;
                _copyToken++;
            }

            _state = state;
            _subText = sub;
            _statusTitle.Text = title;
            ShowSubtitle();

            bool isActive = state == "active";
            bool isWarn = state == "connecting" || state == "stopping";
            bool isErr = state == "error";

            _shieldBadgeBg.Fill = new SolidColorBrush(isActive ? Color.FromRgb(34, 197, 94) : Color.FromRgb(37, 139, 245));

            Color cardFill, borderCol, lineCol;
            if (isActive)
            {
                cardFill = Color.FromArgb(228, 8, 34, 42);
                borderCol = Color.FromRgb(34, 197, 94);
                lineCol = Color.FromArgb(200, 34, 197, 94);
            }
            else if (isWarn)
            {
                cardFill = Color.FromArgb(228, 24, 28, 52);
                borderCol = Color.FromRgb(245, 158, 11);
                lineCol = Color.FromArgb(180, 245, 158, 11);
            }
            else if (isErr)
            {
                cardFill = Color.FromArgb(228, 38, 16, 30);
                borderCol = Color.FromRgb(239, 68, 68);
                lineCol = Color.FromArgb(180, 239, 68, 68);
            }
            else
            {
                cardFill = Color.FromArgb(220, 12, 27, 62);
                borderCol = Color.FromArgb(200, 48, 86, 154);
                lineCol = Color.FromArgb(150, 96, 165, 250);
            }

            _statusCard.Background = new SolidColorBrush(cardFill);
            _statusCard.BorderBrush = new SolidColorBrush(borderCol);
            _statusCard.Effect = new DropShadowEffect
            {
                Color = borderCol,
                BlurRadius = isActive ? 22 : 12,
                ShadowDepth = 0,
                Opacity = isActive ? 0.55 : 0.2
            };

            _lineLeft.Stroke = new LinearGradientBrush(Color.FromArgb(0, lineCol.R, lineCol.G, lineCol.B), lineCol, 0);
            _lineRight.Stroke = new LinearGradientBrush(lineCol, Color.FromArgb(0, lineCol.R, lineCol.G, lineCol.B), 0);

            // Update center icon. Margin is state-independent on purpose: a different
            // offset per state made the badge jump 34px up when the tunnel became active.
            _statusIconContainer.Children.Clear();
            _statusIconContainer.Margin = new Thickness(0, 12, 0, 0);

            if (isActive)
            {
                _statusIconContainer.Children.Add(new Ellipse
                {
                    Fill = new SolidColorBrush(Color.FromRgb(22, 163, 74)),
                    Stroke = new SolidColorBrush(Color.FromRgb(134, 239, 172)),
                    StrokeThickness = 2,
                    Effect = new DropShadowEffect { Color = Color.FromRgb(34, 197, 94), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 }
                });
                _statusIconContainer.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 14,24 L 21,31 L 34,17"),
                    Stroke = Brushes.White,
                    StrokeThickness = 3.8,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                });
            }
            else
            {
                _statusIconContainer.Children.Add(new Ellipse
                {
                    Fill = new SolidColorBrush(Color.FromArgb(235, 18, 38, 78)),
                    Stroke = new SolidColorBrush(borderCol),
                    StrokeThickness = 2,
                    Effect = new DropShadowEffect { Color = borderCol, BlurRadius = 12, ShadowDepth = 0, Opacity = 0.45 }
                });
                _statusIconContainer.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 24,13 L 24,23 M 17.5,17 A 9,9 0 1 0 30.5,17"),
                    Stroke = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                    StrokeThickness = 2.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                });
            }

            // URL Pill visibility
            if (isActive && !string.IsNullOrEmpty(_manager.TunnelUrl))
            {
                _urlText.Text = _manager.TunnelUrl;
                _urlPill.Visibility = Visibility.Visible;
            }
            else
            {
                _urlPill.Visibility = Visibility.Collapsed;
            }

            // Action button style
            if (state == "stopping")
            {
                _actionBtn.IsEnabled = false;
                _btnChrome.Background = new SolidColorBrush(Color.FromRgb(51, 65, 85));
                _btnChrome.BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
                _btnChrome.Effect = null;
                _btnIcon.Visibility = Visibility.Collapsed;
                _btnLabel.Text = "Menghentikan...";
            }
            else if (state == "active" || state == "connecting")
            {
                _actionBtn.IsEnabled = true;
                _btnChrome.Background = new LinearGradientBrush(Color.FromRgb(235, 58, 58), Color.FromRgb(175, 22, 22), 90);
                _btnChrome.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 252, 165, 165));
                _btnChrome.Effect = new DropShadowEffect { Color = Color.FromRgb(239, 68, 68), BlurRadius = 20, ShadowDepth = 0, Opacity = 0.55 };
                _btnIcon.Visibility = Visibility.Visible;
                _btnIcon.Data = Geometry.Parse("M 0,0 H 12 V 12 H 0 Z");
                _btnLabel.Text = "Hentikan Tunnel";
            }
            else
            {
                _actionBtn.IsEnabled = true;
                _btnChrome.Background = new LinearGradientBrush(Color.FromRgb(37, 130, 246), Color.FromRgb(24, 72, 195), 90);
                _btnChrome.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 147, 197, 253));
                _btnChrome.Effect = new DropShadowEffect { Color = Color.FromRgb(59, 130, 246), BlurRadius = 20, ShadowDepth = 0, Opacity = 0.55 };
                _btnIcon.Visibility = Visibility.Visible;
                _btnIcon.Data = Geometry.Parse("M 0,0 L 12,7 L 0,14 Z");
                _btnLabel.Text = "Mulai Tunnel";
            }
        }

        private void OnLog(string level, string msg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (level == "ok" && (msg.Contains("URL tunnel") || msg.Contains("Aplikasi jalan")))
                {
                    ApplyState("active", "Tunnel Aktif", "Akses E-Rapor SD Anda sudah terhubung");
                }
                else if (level == "info" && msg.Contains("Menghentikan"))
                {
                    ApplyState("stopping", "Menghentikan...", "Menutup tunnel dan memulihkan .env...");
                }
                else if (level == "ok" && msg.Contains("dipulihkan"))
                {
                    ApplyState("ready", "Siap", "Klik tombol untuk memulai tunnel");
                }
                else if (level == "error")
                {
                    string shortMsg = msg.Split('\n')[0];
                    if (shortMsg.Length > 44) shortMsg = shortMsg.Substring(0, 44);
                    ApplyState("error", "Terjadi Kesalahan", shortMsg);
                }
            }));
        }

        private void OnToggleClick(object sender, RoutedEventArgs e)
        {
            if (_manager.Running || _state == "connecting")
            {
                ApplyState("stopping", "Menghentikan...", "Menutup tunnel dan server...");
                Task.Run(() =>
                {
                    var res = _manager.StopAll();
                    OnLog(res.Item1 ? "ok" : "error", res.Item2);
                });
            }
            else
            {
                ApplyState("connecting", "Memulai...", "Menghubungkan ke Cloudflare...");
                Task.Run(() =>
                {
                    var res = _manager.StartAll();
                    if (!res.Item1) OnLog("error", "Gagal: " + res.Item2);
                });
            }
        }

        private void CopyUrl()
        {
            if (string.IsNullOrEmpty(_manager.TunnelUrl)) return;
            Clipboard.SetText(_manager.TunnelUrl);

            _copiedVisible = true;
            ShowSubtitle();

            // Restore the normal subtitle later, unless another copy or a state
            // change happened in the meantime (token guard).
            int token = ++_copyToken;
            Task.Delay(2000).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (token != _copyToken) return;
                _copiedVisible = false;
                ShowSubtitle();
            })));
        }

        // Shows the subtitle of the current state, or the "URL disalin" notice
        // in its place while the copy confirmation is active.
        private void ShowSubtitle()
        {
            bool copied = _copiedVisible && _state == "active";
            _statusSub.Text = copied ? CopiedNotice : _subText;
            _statusSub.Foreground = copied ? CopiedBrush : SubBrush;
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_manager.Running)
            {
                var r = MessageBox.Show("Tunnel masih berjalan. Hentikan dan keluar?", "Konfirmasi", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _manager.StopAll();
            }
        }
    }

    public static class Program
    {
        private static TcpListener _lockListener;

        [STAThread]
        public static void Main()
        {
            try
            {
                _lockListener = new TcpListener(IPAddress.Loopback, 47231);
                _lockListener.Start();
            }
            catch
            {
                MessageBox.Show("Tunnel E-Rapor SD sudah berjalan.", "Tunnel E-Rapor SD", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var app = new Application();
            app.Run(new MainWindow());
        }
    }
}
