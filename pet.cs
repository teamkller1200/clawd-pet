// clawd pet: CPU=屈伸の速さ, メモリ=太さ, GPU=体の色と湯気, ディスク=跳ねる高さ。マウスを乗せると数値を表示
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Pet : Form
{
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [StructLayout(LayoutKind.Sequential)] struct MEM { public uint len, load; public ulong t0, t1, t2, t3, t4, t5, t6; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEM m);

    [StructLayout(LayoutKind.Sequential)] struct FMT { public uint status; public double value; }
    [StructLayout(LayoutKind.Sequential)] struct ITEM { public IntPtr name; public FMT v; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string src, IntPtr user, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr c);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr c, uint fmt, IntPtr type, out FMT v);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhGetFormattedCounterArray(IntPtr c, uint fmt, ref uint size, out uint count, IntPtr buf);
    const uint PDH_DOUBLE = 0x200, PDH_NOCAP100 = 0x8000;

    const int P = 6, W = 13, H = 8, TH = 30, SH = 2 * P; // TH=数値表示の高さ, SH=湯気の高さ
    static readonly string[] Stand = {
        "..#########..",
        "..##e###e##..",
        "..##e###e##..",
        "#############",
        "#############",
        "..#########..",
        "..#.#...#.#..",
        "..#.#...#.#..",
    };
    // 屈んだ姿勢: 体を 1 段下げ、脚を 1 段に縮める
    static readonly string[] Crouch = {
        ".............",
        "..#########..",
        "..##e###e##..",
        "..##e###e##..",
        "#############",
        "#############",
        "..#########..",
        "..#.#...#.#..",
    };
    static readonly Brush steam = new SolidBrush(Color.FromArgb(210, 210, 210));
    readonly Font font = new Font("Consolas", 9);
    Brush body = new SolidBrush(Color.FromArgb(217, 119, 87));
    IntPtr query, diskCounter, gpuCounter;
    long pIdle, pKer, pUsr;
    float cpu, mem, gpu, disk, x, phase, step;
    int frame, tick, baseTop, jump;
    bool hover, blinking;
    int blinkIn = 30;
    static readonly Random rnd = new Random();
    Point drag;

    Pet()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        BackColor = TransparencyKey = Color.Magenta; DoubleBuffered = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(W * P * 2, TH + SH + H * P); // 横幅は最大の太さ(2倍)ぶん確保
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Left + wa.Width / 2, wa.Bottom - Height); x = Left; baseTop = Top;

        var menu = new ContextMenuStrip(); menu.Items.Add("終了", null, (s, e) => Close()); ContextMenuStrip = menu;
        MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) drag = e.Location; };
        MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) { Location = new Point(Left + e.X - drag.X, Top + e.Y - drag.Y); x = Left; baseTop = Top; } };
        MouseEnter += (s, e) => { hover = true; Invalidate(); };
        MouseLeave += (s, e) => { hover = false; Invalidate(); };

        // カウンターが無い環境では 0 のまま動く
        if (PdhOpenQuery(null, IntPtr.Zero, out query) == 0)
        {
            PdhAddEnglishCounter(query, @"\PhysicalDisk(_Total)\% Idle Time", IntPtr.Zero, out diskCounter);
            PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpuCounter);
            PdhCollectQueryData(query); // レート系カウンターは 2 回目の収集から値が出る
        }
        GetSystemTimes(out pIdle, out pKer, out pUsr);
        Sample();
        var timer = new Timer { Interval = 100 };
        timer.Tick += (s, e) => Step();
        timer.Start();
    }

    // Alt+Tab に出さない
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; return c; } }

    static float Clamp(double v) { return (float)Math.Max(0, Math.Min(1, v)); }

    void Sample()
    {
        long i, k, u; GetSystemTimes(out i, out k, out u);
        long total = (k - pKer) + (u - pUsr); // kernel には idle が含まれる
        if (total > 0) cpu = 1f - (float)(i - pIdle) / total;
        pIdle = i; pKer = k; pUsr = u;
        var m = new MEM { len = (uint)Marshal.SizeOf(typeof(MEM)) };
        if (GlobalMemoryStatusEx(ref m)) mem = m.load / 100f;

        if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
        {
            FMT v;
            if (diskCounter != IntPtr.Zero && PdhGetFormattedCounterValue(diskCounter, PDH_DOUBLE | PDH_NOCAP100, IntPtr.Zero, out v) == 0 && v.status <= 1)
                disk = Clamp(1 - v.value / 100);
            if (gpuCounter != IntPtr.Zero) gpu = ReadGpu();
        }

        var t = gpu;
        var old = body;
        body = new SolidBrush(Color.FromArgb(217 + (int)(13 * t), 119 - (int)(89 * t), 87 - (int)(62 * t))); // オレンジ→赤
        old.Dispose();
        Invalidate();
    }

    // タスクマネージャーと同じく、エンジン種別(3d, compute, copy...)ごとに全プロセスを合計し、その最大値を GPU 使用率とする
    float ReadGpu()
    {
        uint size = 0, count;
        PdhGetFormattedCounterArray(gpuCounter, PDH_DOUBLE | PDH_NOCAP100, ref size, out count, IntPtr.Zero);
        if (size == 0) return 0;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(gpuCounter, PDH_DOUBLE | PDH_NOCAP100, ref size, out count, buf) != 0) return 0;
            var sums = new Dictionary<string, double>();
            int step = Marshal.SizeOf(typeof(ITEM));
            double max = 0;
            for (int n = 0; n < count; n++)
            {
                var it = (ITEM)Marshal.PtrToStructure(buf + n * step, typeof(ITEM));
                if (it.v.status > 1) continue;
                string name = Marshal.PtrToStringUni(it.name);
                int p = name.LastIndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
                string key = p < 0 ? name : name.Substring(p);
                double s; sums.TryGetValue(key, out s);
                sums[key] = s += it.v.value;
                if (s > max) max = s;
            }
            return Clamp(max / 100);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    void Step()
    {
        if (++tick % 10 == 0) Sample(); // 1秒ごとに計測
        if (--blinkIn <= 0) // 0.2 秒目を閉じ、2〜6 秒あけて次の瞬き
        {
            blinking = !blinking;
            blinkIn = blinking ? 2 : rnd.Next(20, 60);
            Invalidate();
        }
        if (hover) { jump = 0; MoveTo((int)x, baseTop); return; } // 数値を読めるように止まる
        if (cpu >= 0.05f) // 5%未満は寝ていて足踏みしない
        {
            step += cpu; // CPU 100% で 0.1 秒ごと、10% で 1 秒ごとに立つ/屈むを入れ替える
            if (step >= 1) { step = 0; frame ^= 1; Invalidate(); }
        }
        if (disk >= 0.02f) { phase += 0.6f; jump = (int)(Math.Abs(Math.Sin(phase)) * (4 + disk * 36)); }
        else jump = 0;
        MoveTo((int)x, baseTop - jump);
    }

    void MoveTo(int l, int t) { if (l != Left || t != Top) Location = new Point(l, t); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        bool sleep = cpu < 0.05f;
        float pw = P * (0.5f + mem * 1.5f); // メモリ 0%→0.5倍, 100%→2倍
        float ox = (ClientSize.Width - W * pw) / 2;
        int top = TH + SH;

        if (hover)
        {
            g.FillRectangle(Brushes.Black, 0, 0, ClientSize.Width, TH - 2);
            g.DrawString(string.Format("CPU {0,3:0}%  MEM {1,3:0}%\nGPU {2,3:0}%  DSK {3,3:0}%", cpu * 100, mem * 100, gpu * 100, disk * 100),
                font, Brushes.White, 2, 0);
        }
        if (gpu >= 0.8f) // 湯気: 1秒ごとに左右が入れ替わる
        {
            int s = (tick / 10) & 1;
            foreach (int c in new[] { 4, 8 })
                g.FillRectangle(steam, (int)(ox + (c + s) * pw), TH + (c == 4 ? 0 : P), (int)pw, P);
        }

        var art = sleep || frame == 0 ? Stand : Crouch;
        int eyeTop = art == Stand ? 1 : 2;
        for (int r = 0; r < H; r++)
        {
            string row = art[r];
            for (int c = 0; c < W; c++)
            {
                char ch = row[c];
                if (ch == '.') continue;
                Brush b = ch == 'e' && !((sleep || blinking) && r == eyeTop) ? Brushes.Black : body; // 寝ているときと瞬き中は目が細くなる
                int l = (int)(ox + c * pw), rr = (int)(ox + (c + 1) * pw);
                g.FillRectangle(b, l, top + r * P, rr - l, P);
            }
        }
    }

    [STAThread] static void Main() { Application.Run(new Pet()); }
}
