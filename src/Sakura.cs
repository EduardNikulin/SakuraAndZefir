using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

partial class Goose : Form
{
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    struct RECT
    {
        public int l, t, r, b;
    }

    protected override bool ShowWithoutActivation
    {
        get
        {
            return true;
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08080000 | 0x80;
            return p;
        }
    }

    Random rand = new Random();
    Timer timer = new Timer();
    double x, y, vx, vy, angle, phase, shake;
    int ticks, wait, spin, dir = 1;
    bool drag, paused, climb = true;
    Point last;
    Rectangle area;
    static Bitmap poses = new Bitmap(typeof(Goose).Assembly.GetManifestResourceStream("play"));
    Goose buddy, leader;
    int scene, pose = -1;
    double nextGame = 8, sceneTime, held;
    bool bread;
    Goose Root
    {
        get
        {
            return leader ?? this;
        }
    }

    void UpdatePair()
    {
        if (mode != 3)
        {
            if (buddy != null)
            {
                buddy.Hide();
                buddy.timer.Stop();
            }

            scene = 0;
            pose = -1;
            return;
        }

        if (buddy == null)
        {
            buddy = new Goose(this);
            buddy.timer.Stop();
        }

        var b = buddy;
        b.speed = speed;
        b.tempo = tempo;
        b.delay = delay;
        b.climb = climb;
        b.roam = roam;
        if (!b.Visible)
        {
            b.area = area;
            b.x = Math.Min(area.Right - 65, x + 255);
            b.y = area.Bottom - 48;
            b.dir = -1;
            b.nextTrip = b.clock + rand.Next(17, 26);
            b.wait = rand.Next(10000, 15000);
            b.air = false;
            b.transfer = false;
            b.rails.Clear();
            b.target = new Rail();
            b.pose = -1;
            b.ApplyShare(true);
            b.Location = new Point((int)b.x - 76, (int)b.y - 76);
            b.Show();
            nextGame = clock + 7;
        }
    }

    void StopGame()
    {
        if (scene == 0)
            return;
        queued = 0;
        scene = 0;
        pose = -1;
        buddy.pose = -1;
        nextGame = clock + rand.Next(24, 43);
        foreach (var p in new[]
        {
            this,
            buddy
        }

        )
        {
            p.rails.Clear();
            p.wait = p == this ? rand.Next(5800, 9600) : rand.Next(12000, 18000);
            p.rest = 0;
            p.angle = 0;
            p.endX = p.x;
        }
    }

    static Bitmap games = new Bitmap(typeof(Goose).Assembly.GetManifestResourceStream("games"));
    int meals, queued;
    double home, span;
    int girlShare = 50, birdShare = 50;
    int Share
    {
        get
        {
            return leader != null || mode == 2 ? Root.birdShare : Root.girlShare;
        }
    }

    static int monitorStamp;
    static Screen[] knownScreens;
    static Screen[] Monitors()
    {
#if PET_TESTS
if(singleScreen)return new[]{Screen.PrimaryScreen};
#endif
        int now = Environment.TickCount;
        if (knownScreens != null && unchecked((uint)(now - monitorStamp)) < 900)
            return knownScreens;
        monitorStamp = now;
        var m = (Screen[])Screen.AllScreens.Clone();
        Array.Sort(m, (a, b) => a.Primary != b.Primary ? (a.Primary ? -1 : 1) : String.CompareOrdinal(a.DeviceName, b.DeviceName));
        return knownScreens = m;
    }

    int Weight(Rectangle r)
    {
        var m = Monitors();
        if (m.Length < 2)
            return 100;
        if (r == m[0].WorkingArea)
            return Share;
        if (r == m[1].WorkingArea)
            return 100 - Share;
        return 0;
    }

    bool Allowed(Rectangle r)
    {
        return Weight(r) > 0;
    }

    double balance, manualUntil;
    double Cycle
    {
        get
        {
            return (leader == null ? 82 : 103) * Math.Max(1, 6.0 / Math.Max(1, Math.Min(Share, 100 - Share)));
        }
    }

    void PlanStay()
    {
        int w = Weight(area);
        double seconds = w == 0 ? 0 : w == 100 ? 3600 : Cycle * w / 100;
        nextTrip = clock + seconds;
    }

    void ApplyShare(bool initial)
    {
        if (transfer && !Allowed(destination))
        {
            transfer = air = false;
            area = Screen.FromPoint(new Point((int)x, (int)y)).WorkingArea;
            rails.Clear();
        }

        if (initial && !Allowed(area))
        {
            foreach (var m in Monitors())
                if (Allowed(m.WorkingArea))
                {
                    area = m.WorkingArea;
                    x = area.Left + (leader == null ? 120 : 320);
                    y = area.Bottom - 48;
                    target = new Rail();
                    rails.Clear();
                    break;
                }
        }

        balance = area == Monitors()[0].WorkingArea ? 0 : Cycle * Share * (100 - Share) / 10000.0;
        PlanStay();
    }

    void Budget()
    {
        var m = Monitors();
        if (m.Length < 2 || !roam || drag || transfer || paused || clock < manualUntil)
            return;
        bool first = area == m[0].WorkingArea;
        balance += dt * ((first ? 100 : 0) - Share) / 100.0;
        if (Root.scene != 0 || air || dropped || OtherFlying())
            return;
        double limit = Cycle * Share * (100 - Share) / 10000.0;
        if (Allowed(area) && (Weight(area) == 100 || (first ? balance < limit : balance > 0) && clock < nextTrip + Cycle))
            return;
        Rectangle dest = first ? m[1].WorkingArea : m[0].WorkingArea;
        if (!Allowed(dest))
            dest = m[1].WorkingArea;
        if (dest != area && Allowed(dest))
            Go(dest);
    }

    Rail play;
    int way;
    double meetA, meetB;
    bool CanMeet(Rectangle r)
    {
        return (area == r || Allowed(r)) && (buddy.area == r || buddy.Allowed(r));
    }

    void StartGame(bool feed, Goose requester = null)
    {
        if (mode != 3 || scene == 4)
            return;
        if (feed && bread && scene != 0)
        {
            queued = Math.Min(queued + 1, Math.Max(0, 2 - meals));
            return;
        }

        if (buddy == null)
            UpdatePair();
        var b = buddy;
        var host = requester ?? this;
        if (!CanMeet(host.area))
            host = host == this ? b : this;
        if (!CanMeet(host.area))
        {
            nextGame = clock + 8;
            return;
        }

        paused = false;
        StopGame();
        bread = feed;
        scene = 1;
        sceneTime = 0;
        host.Scan();
        var other = host == this ? b : this;
        int min = feed ? 134 : 355;
        play = host.rails[0];
        double score = double.MaxValue;
        foreach (var a in host.rails)
        {
            if (a.right - a.left < min)
                continue;
            bool under = Math.Abs(host.y + 48 - a.top) < 8 && host.x >= a.left - 3 && host.x <= a.right + 3;
            bool near = other.area == host.area && Math.Abs(other.y + 48 - a.top) < 8 && other.x >= a.left - 3 && other.x <= a.right + 3;
            double cost = under ? 0 : near ? 1 : 2 + Math.Abs(a.top - host.y - 48);
            if (cost < score)
            {
                score = cost;
                play = a;
            }
        }

        if (feed)
        {
            meetA = Math.Max(play.left + 134, Math.Min(play.right, host == this ? x : b.x + 112));
            meetB = meetA - 110;
        }
        else
        {
            way = x >= b.x ? 1 : -1;
            span = Math.Min(395, (play.right - play.left) / 2.0);
            home = Math.Max(play.left + span, Math.Min(play.right - span, x + way * (span - 120)));
            meetB = home - way * span;
            meetA = meetB + way * 120;
        }

        foreach (var p in new[]
        {
            this,
            b
        }

        )
        {
            p.air = p.transfer = p.dropped = false;
            p.rest = 0;
            p.pose = -1;
            p.angle = 0;
            p.nextTrip = Math.Max(p.nextTrip, p.clock + 15);
            p.target = play;
        }

        arena = host.area;
    }

    Rectangle arena;
    bool Approach(double goal, double floor, double delta)
    {
        double dx = goal - x, dy = floor - y, d = Math.Sqrt(dx * dx + dy * dy);
        if (d < 1)
        {
            x = goal;
            y = floor;
            area = Root.arena;
            rest = 1;
            return true;
        }

        double distance = Math.Min(d, delta * Math.Min(470, Math.Max(100, 105 + d * .50)));
        if (Math.Abs(dx) > 1)
            dir = Math.Sign(dx);
        rest = 0;
        anim += distance / 32;
        x += dx / d * distance;
        y += dy / d * distance;
        return false;
    }

    bool FollowSurface()
    {
        if (play.id == IntPtr.Zero)
            return true;
        var a = area;
        area = arena;
        Scan();
        area = a;
        int at = rails.FindIndex(q => q.id == play.id && q.right - q.left >= (bread ? 134 : 2 * span));
        if (at < 0)
            return false;
        Rail r = rails[at];
        double dx = r.left - play.left;
        if (bread)
            dx = Math.Max(r.left + 134, Math.Min(r.right, meetA + dx)) - meetA;
        else
            dx = Math.Max(r.left + span, Math.Min(r.right - span, home + dx)) - home;
        double dy = r.top - play.top;
        meetA += dx;
        meetB += dx;
        home += dx;
        if (scene >= 2)
        {
            x += dx;
            buddy.x += dx;
            y += dy;
            buddy.y += dy;
        }

        play = r;
        target = buddy.target = r;
        return true;
    }

    void PairStep()
    {
        var b = buddy;
        if (paused)
            return;
        if (drag || b.drag || dropped || b.dropped)
        {
            StopGame();
            nextGame = clock + 10;
            return;
        }

        if (scene == 0)
        {
            if (clock >= nextGame && !air && !b.air)
            {
                if (area == b.area && (!roam || ((Weight(area) == 100 || nextTrip - clock > 9) && (b.Weight(area) == 100 || b.nextTrip - b.clock > 9))))
                    StartGame(!bread);
                else
                    nextGame = clock + 6;
            }

            return;
        }

        if (ticks % 6 == 0 && !FollowSurface())
        {
            StopGame();
            return;
        }

        if (scene == 1)
        {
            bool readyA = Approach(meetA, play.top - 48, dt), readyB = b.Approach(meetB, play.top - 48, dt);
            if (!readyA || !readyB)
            {
                sceneTime += dt;
                if (sceneTime > 24)
                {
                    StopGame();
                    return;
                }

                if (bread && readyA)
                {
                    dir = b.x < x ? -1 : 1;
                    double call = sceneTime % 3.2;
                    pose = call < .75 ? 30 : call < 1.6 ? 31 : call < 2.25 ? 30 : 32;
                }
                else
                    pose = -1;
                if (readyB)
                    b.dir = x < b.x ? -1 : 1;
                return;
            }

            pose = b.pose = -1;
            scene = 2;
            sceneTime = 0;
            endX = x;
            b.endX = b.x;
        }

        sceneTime += dt;
        double t = sceneTime;
        if (scene != 4 || t < 3)
            dir = bread ? -1 : 1;
        b.dir = 1;
        rest = b.rest = 0;
        double floor = play.top - 48;
        if (scene == 4)
        {
            double w = Math.Sin(t * 3.3), strength = Math.Min(1, (10 - t) * .85);
            b.pose = 10 + (t < .85 ? 0 : t < 3 ? 1 : t < 8.5 ? 2 : 3);
            b.angle = 22 * w * strength;
            b.x = meetA - 126 + 8 * w * strength;
            if (t < 3)
            {
                pose = 14 + (t < .75 ? 0 : t < 1.6 ? 1 : t < 2.35 ? 2 : 3);
                y = floor - Math.Abs(Math.Sin(t * 3.4)) * 2.3;
                angle = Math.Sin(t * 2.7) * 2;
            }
            else
            {
                if (pose >= 0)
                    dir = 1;
                pose = -1;
                angle = 0;
                y = floor;
                double leftEdge = Math.Max(play.left, b.x + 89);
                if (x >= play.right)
                    dir = -1;
                if (x <= leftEdge)
                    dir = 1;
                double before = x;
                x = Math.Max(leftEdge, Math.Min(play.right, x + dir * dt * speed));
                anim += Math.Abs(before - x) * tempo / speed;
            }

            if (t >= 10)
            {
                y = floor;
                b.dir = -1;
                StopGame();
            }
        }
        else if (bread)
        {
            if (scene == 2)
            {
                pose = 30;
                rest = 1;
                b.anim += dt * 5;
                b.x = Math.Min(x - 104, b.x + 115 * dt);
                if (b.x >= x - 104.1 || t > 1.5)
                {
                    b.x = x - 104;
                    scene = 3;
                    sceneTime = 0;
                }
            }
            else
            {
                pose = t < .55 ? 18 : t < 1.08 ? 19 : t < 1.57 ? 20 : t < 2.24 ? 18 : 21;
                b.pose = t < .5 ? -1 : t < 1.33 ? 3 : t < 2.36 ? 5 : 25;
                b.angle = t > 1.33 && t < 2.36 ? Math.Sin(t * 14) * 6 : 0;
                b.x = x - 104 + Math.Sin(Math.Min(1, t / 2.5) * Math.PI) * 6;
                if (t >= 2.85)
                {
                    meals++;
                    b.angle = 0;
                    if (meals >= 3)
                    {
                        meals = 0;
                        queued = 0;
                        scene = 4;
                        sceneTime = 0;
                    }
                    else if (queued > 0)
                    {
                        queued--;
                        sceneTime = 0;
                    }
                    else
                    {
                        dir = 1;
                        b.dir = -1;
                        StopGame();
                    }
                }
            }
        }
        else
        {
            // Match the stride cycle to the distance covered. Both paths have zero velocity at each turn.
            double turn = 3.75;
            int leg = Math.Min(2, (int)(t / turn));
            double u = Math.Min(1, (t - leg * turn) / turn);
            int sign = leg % 2 == 0 ? way : -way;
            double start = home - sign * span;
            double oldX = x, oldBird = b.x;
            double run = Ease(u / .775);
            x = start + sign * (120 + (2 * span - 120) * run);
            double chase = Ease((u - .04) / .92);
            b.x = start + sign * (2 * span * chase);
            b.dir = sign;
            dir = sign;
            pose = -1;
            b.pose = -1;
            double leap = Math.Max(0, (u - .775) / .225);
            if (u > .70 && u < .91)
                b.pose = u < .84 ? 24 : 4;
            y = floor;
            if (leap > 0)
            {
                double arc = 4 * leap * (1 - leap);
                x = home + sign * (span - 120 * Ease(leap));
                y = floor - 98 * arc;
                dir = leap < .15 ? sign : -sign;
                pose = leap > .09 && leap < .91 ? 23 : -1;
                if (u > .96)
                    b.dir = -sign;
            }

            anim += Math.Abs(x - oldX) / 37;
            b.anim += Math.Abs(b.x - oldBird) / 36;
            if (t >= turn * 3)
            {
                y = floor;
                dir = -way;
                b.dir = way;
                StopGame();
            }
        }

        endX = x;
        b.endX = b.x;
    }

    void Extra(Graphics g, int n)
    {
        int[] tops =
        {
            0,
            304,
            627,
            940
        }, bottom =
        {
            289,
            626,
            938,
            1254
        };
        int[] foot =
        {
            274,
            273,
            273,
            274,
            623,
            624,
            624,
            623,
            935,
            930,
            932,
            933,
            1246,
            1186,
            1226,
            1219
        };
        int[] center =
        {
            159,
            473,
            783,
            1096,
            163,
            474,
            786,
            1094,
            163,
            456,
            762,
            1090,
            160,
            463,
            780,
            1091
        };
        int row = n / 4, l = (int)Math.Round((n % 4) * 313.5), top = tops[row], h = bottom[row] - top;
        float k = n < 4 ? .405f : n >= 14 ? .36f : .354f;
        if (n == 11)
            top = 626;
        if (n == 13)
            top = 944;
        if (n < 4)
            g.TranslateTransform(0, (float)(-3 * Math.Abs(Math.Sin(sceneTime * 3.3))));
        Tile(g, n, games, new RectangleF((l - center[n]) * k, 48 + (top - foot[n]) * k, 312 * k, h * k), new RectangleF(l, top, 312, h));
        if (n == 10 && sceneTime < 1.55)
        {
            double t = (sceneTime - 1.08) / .47;
            g.TranslateTransform(36 + (float)t * 12, 40 * (float)(t * t));
            Tile(g, 54, poses, new RectangleF(0, 0, 11, 10), new RectangleF(1420, 285, 32, 31));
        }
    }

    static Bitmap emotes = new Bitmap(typeof(Goose).Assembly.GetManifestResourceStream("emotes"));
    static void DrawEmote(Graphics g, int cell)
    {
        int[] centers =
        {
            311,
            769,
            1226,
            305,
            749,
            1224
        }, feet =
        {
            447,
            441,
            443,
            997,
            998,
            998
        };
        int left = 512 * (cell % 3), top = cell < 3 ? 0 : 469;
        float scale = cell < 3 ? .249f : .216f;
        int h = cell < 3 ? 463 : 552;
        Tile(g, 55 + cell, emotes, new RectangleF((left - centers[cell]) * scale, 48 + (top - feet[cell]) * scale, 512 * scale, h * scale), new RectangleF(left, top, 512, h));
    }

    void DrawPose(Graphics g, int index)
    {
        int[] left =
        {
            55,
            535,
            1030,
            48,
            540,
            1050
        }, right =
        {
            465,
            987,
            1515,
            485,
            982,
            1500
        };
        int[] foot =
        {
            552,
            552,
            548,
            940,
            949,
            948
        }, center =
        {
            270,
            754,
            1225,
            257,
            735,
            1244
        };
        int top = index < 3 ? 15 : 615;
        float k = index < 3 ? .225f : .258f;
        if (index == 2 && sceneTime > 1 && sceneTime < 1.55)
        {
            double t = (sceneTime - 1) / .55;
            g.DrawImage(poses, new RectangleF(43 + (float)t * 5, -11 + 55 * (float)(t * t), 8, 7), new RectangleF(1420, 285, 32, 31), GraphicsUnit.Pixel);
        }

        int l = left[index], w = right[index] - l, h = foot[index] + 12 - top;
        Tile(g, 16 + index, poses, new RectangleF((l - center[index]) * k, 48 + (top - foot[index]) * k, w * k, h * k), new RectangleF(l, top, w, h));
    }

    Goose(Goose parent = null)
    {
        leader = parent;
        Text = "PinkGoose.Zefir.Sweep.v1";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(152, 152);
        Shown += delegate
        {
            if (leader == null)
            {
                UpdatePair();
                Weather(petals);
            }

            Render();
        };
        area = Screen.PrimaryScreen.WorkingArea;
        x = area.Left + 100;
        y = area.Bottom - 48;
        Location = new Point((int)x - 76, (int)y - 76);
        Cursor = Cursors.Hand;
        wait = 5500;
        var menu = new ContextMenuStrip();
        var pause = menu.Items.Add("Пауза");
        pause.Click += delegate
        {
            Root.paused = !Root.paused;
            pause.Text = Root.paused ? "Продолжить" : "Пауза";
        };
        if (leader == null)
        {
            mode = 3;
            ReadPrefs();
            ApplyShare(true);
            Location = new Point((int)x - 76, (int)y - 76);
        }
        else
        {
            mode = 2;
            Text = "Sakura companion";
        }

        menu.Items.Insert(0, new ToolStripMenuItem("Настройки Сакуры…", null, delegate
        {
            Root.Settings();
        }));
        var displays = new ToolStripMenuItem("Перейти на экран");
        menu.Items.Add(displays);
        menu.Opening += delegate
        {
            displays.Visible = Monitors().Length > 1;
            displays.DropDownItems.Clear();
            int k = 0;
            foreach (var screen in Monitors())
            {
                var dest = screen.WorkingArea;
                var item = new ToolStripMenuItem("Экран " + (++k) + "   " + screen.Bounds.Width + " × " + screen.Bounds.Height);
                item.Checked = area == dest;
                item.Enabled = Allowed(dest) && area != dest;
                if (!Allowed(dest))
                    item.Text += "   (0%)";
                item.Click += delegate
                {
                    Root.StopGame();
                    Root.paused = false;
                    pause.Text = "Пауза";
                    manualUntil = clock + 25;
                    Go(dest);
                };
                displays.DropDownItems.Add(item);
            }
        };
        menu.Items.Add("Прыгнуть сейчас", null, delegate
        {
            Root.StopGame();
            Root.paused = false;
            pause.Text = "Пауза";
            wait = 0;
            rest = 0;
        });
        menu.Items.Add("На панель задач", null, delegate
        {
            Root.StopGame();
            transfer = false;
            Scan();
            Jump(rails.Count > 0 ? rails[0] : new Rail { left = area.Left + 54, right = area.Right - 54, top = area.Bottom });
            wait = 9000;
        });
        var chase = menu.Items.Add("Догонялки", null, delegate
        {
            Root.StartGame(false, this);
        });
        var feed = menu.Items.Add("Покормить хлебом", null, delegate
        {
            Root.StartGame(true, this);
        });
        menu.Opening += delegate
        {
            feed.Visible = chase.Visible = Root.mode == 3;
            feed.Enabled = chase.Enabled = Root.scene != 4 && Root.buddy != null && (Root.CanMeet(Root.area) || Root.CanMeet(Root.buddy.area));
            feed.Text = Root.scene == 4 ? "Гусь отдыхает" : "Покормить хлебом  ·  " + Root.meals + "/3";
        };
        menu.Items.Add("Закрыть", null, delegate
        {
            Root.Close();
        });
        ContextMenuStrip = menu;
        timer.Interval = 15;
        timer.Tick += delegate
        {
            if (paused && !drag && (buddy == null || !buddy.drag))
                return;
            Step();
            bool pair = mode == 3 && buddy != null;
            if (pair)
            {
                buddy.Step();
                PairStep();
            }

            Present();
            if (pair)
                buddy.Present();
        };
        timer.Start();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Root.StopGame();
        held = clock;
        transfer = false;
        air = false;
        drag = Capture = true;
        last = MousePosition;
        vx = vy = shake = 0;
        angle = 0;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && drag)
        {
            drag = false;
            manualUntil = clock + 30;
            balance = 0;
            dropped = true;
            wait = 200;
            vx = Limit(vx, 14);
            vy = Limit(vy, 14);
        }
    }

    static double Limit(double n, double m)
    {
        return Math.Max(-m, Math.Min(m, n));
    }

    [DllImport("user32.dll")]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    delegate bool Callback(IntPtr h, IntPtr data);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(Callback f, IntPtr data);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int id, out RECT r, int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr h, int id, out int state, int size);
    struct Rail
    {
        public IntPtr id;
        public int left, right, top;
    }

    System.Collections.Generic.List<Rail> rails = new System.Collections.Generic.List<Rail>();
    Rail target;
    bool dropped;
    int rest;
    void Scan()
    {
        rails.Clear();
        rails.Add(new Rail { left = area.Left + 54, right = area.Right - 54, top = area.Bottom });
        var covers = new System.Collections.Generic.List<Rectangle>();
        EnumWindows(delegate (IntPtr h, IntPtr data)
        {
            RECT r;
            int hidden;
            if (h == Handle || (buddy != null && h == buddy.Handle) || (leader != null && h == leader.Handle) || !IsWindowVisible(h) || IsIconic(h) || (DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0))
                return true;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0 && !GetWindowRect(h, out r))
                return true;
            var cls = new System.Text.StringBuilder(256);
            GetClassName(h, cls, 256);
            if (cls.ToString() == "XamlExplorerHostIslandWindow" || cls.ToString() == "WindhawkDesktopSnowfallOverlay")
                return true;
            var b = Rectangle.Intersect(area, Rectangle.FromLTRB(r.l, r.t, r.r, r.b));
            if (b.Width < 40 || b.Height < 30)
                return true;
            if (b.Top >= area.Top + 122 && b.Width >= 150 && b.Height >= 70)
            {
                // Subtract occluded spans in order instead of testing every horizontal pixel.
                int start = b.Left;
                foreach (var c in covers)
                {
                    if (c.Top > b.Top + 2 || c.Bottom <= b.Top || c.Right <= start)
                        continue;
                    if (c.Left >= b.Right)
                        break;
                    if (c.Left - start >= 140)
                        rails.Add(new Rail { id = h, left = start + 53, right = c.Left - 53, top = b.Top });
                    start = Math.Max(start, c.Right);
                    if (start >= b.Right)
                        break;
                }

                if (b.Right - start >= 140)
                    rails.Add(new Rail { id = h, left = start + 53, right = b.Right - 53, top = b.Top });
            }

            int insert = covers.Count;
            while (insert > 0 && covers[insert - 1].Left > b.Left)
                insert--;
            covers.Insert(insert, b);
            return b != area;
        }, IntPtr.Zero);
    }

    int speed = 55, tempo = 4, delay = 15, mode = 0;
    string pref = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SakuraBloom.ini");
    bool air;
    double fromX, fromY, endX, progress, duration, anim;
    void ReadPrefs()
    {
        try
        {
            var a = File.ReadAllLines(pref);
            speed = int.Parse(a[0]);
            tempo = int.Parse(a[1]);
            delay = int.Parse(a[2]);
            mode = int.Parse(a[3]);
            climb = a[4] == "1";
            petals = a.Length < 8 || a[7] == "1";
            roam = a.Length < 7 || a[6] == "1";
            if (a.Length >= 10)
            {
                girlShare = Math.Min(100, Math.Max(0, int.Parse(a[8])));
                birdShare = Math.Min(100, Math.Max(0, int.Parse(a[9])));
            }
        }
        catch
        {
        }
    }

    bool petals = true;
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
    static extern IntPtr GetProcAddress(IntPtr m, string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int SetPetals(int enabled);
    static SetPetals weather;
    void Weather(bool value)
    {
        try
        {
            if (value && weather == null)
            {
                byte[] bytes;
                using (var input = typeof(Goose).Assembly.GetManifestResourceStream("weather"))
                using (var data = new MemoryStream())
                {
                    input.CopyTo(data);
                    bytes = data.ToArray();
                }

                string dirPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SakuraBloom");
                Directory.CreateDirectory(dirPath);
                using (var hash = System.Security.Cryptography.SHA256.Create())
                {
                    string digest = Convert.ToBase64String(hash.ComputeHash(bytes));
                    string path = Path.Combine(dirPath, "Petals-" + BitConverter.ToString(hash.ComputeHash(bytes), 0, 8).Replace("-", "") + ".dll");
                    if (!File.Exists(path))
                        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            file.Write(bytes, 0, bytes.Length);
                    using (var file = File.OpenRead(path))
                    {
                        if (Convert.ToBase64String(hash.ComputeHash(file)) != digest)
                            throw new IOException("Повреждён модуль лепестков.");
                        IntPtr lib = LoadLibraryEx(path, IntPtr.Zero, 0x800);
                        if (lib == IntPtr.Zero)
                            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                        weather = (SetPetals)Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib, "Petals"), typeof(SetPetals));
                    }
                }
            }

            if (weather != null && weather(value ? 1 : 0) == 0)
                throw new Exception("Ошибка графического модуля.");
            petals = value;
        }
        catch (Exception ex)
        {
            petals = false;
            MessageBox.Show("Не удалось включить лепестки. " + ex.Message);
        }
    }

    static double Ease(double u)
    {
        u = Math.Max(0, Math.Min(1, u));
        return u * u * (3 - 2 * u);
    }

    double crossing, viaX, viaY;
    bool via;
    void Route()
    {
        via = false;
        if (area == destination)
            return;
        bool across = destination.Left >= area.Right || destination.Right <= area.Left;
        int lo = across ? Math.Max(area.Top, destination.Top) + 77 : Math.Max(area.Left, destination.Left) + 60;
        int hi = across ? Math.Min(area.Bottom, destination.Bottom) - 52 : Math.Min(area.Right, destination.Right) - 60;
        if (lo >= hi)
            return;
        viaX = across ? (destination.Left >= area.Right ? area.Right : area.Left) : Math.Max(lo, Math.Min(hi, (x + endX) / 2));
        viaY = across ? Math.Max(lo, Math.Min(hi, Math.Min(area.Bottom, destination.Bottom) - 174)) : (destination.Top >= area.Bottom ? area.Bottom : area.Top);
        double a = across ? Math.Abs(viaX - x) : Math.Abs(viaY - y);
        double b = across ? Math.Abs(endX - viaX) : Math.Abs(destination.Bottom - 48 - viaY);
        crossing = Math.Max(.08, Math.Min(.92, a / Math.Max(1, a + b)));
        via = true;
    }

    void Fly(double u)
    {
        double t = Ease(u);
        if (via && transfer)
        {
            bool across = destination.Left >= area.Right || destination.Right <= area.Left;
            double mix = t < crossing ? Ease(t / crossing) : Ease((t - crossing) / (1 - crossing));
            double ax = t < crossing ? fromX : viaX, ay = t < crossing ? fromY : viaY;
            double bx = t < crossing ? viaX : endX, by = t < crossing ? viaY : target.top - 48;
            x = across ? fromX + (endX - fromX) * t : ax + (bx - ax) * mix;
            y = across ? ay + (by - ay) * mix : fromY + (target.top - 48 - fromY) * t;
            return;
        }

        double lift = Math.Min(145, 53 + Math.Abs(endX - fromX) * .12);
        x = fromX + (endX - fromX) * t;
        y = fromY + (target.top - 48 - fromY) * t - 4 * t * (1 - t) * lift;
    }

    bool roam = true, transfer;
    Rectangle destination;
    double nextTrip = 34;
    void Go(Rectangle r)
    {
        if (!Allowed(r))
            return;
        destination = r;
        transfer = true;
        nextTrip = clock + rand.Next(29, 53);
        Jump(new Rail { left = r.Left + 64, right = r.Right - 64, top = r.Bottom });
        endX = r.Left + r.Width * (x < r.Left ? .22 : x > r.Right ? .78 : .5);
        duration = 60 * Math.Max(2.4, Math.Sqrt(Math.Pow(endX - x, 2) + Math.Pow(r.Bottom - 48 - y, 2)) / 350);
        Route();
        dir = endX >= x ? 1 : -1;
    }

    class Preferences : Form
    {
        Goose pet;
        public Bitmap frame;
        readonly bool multi = Monitors().Length > 1;
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80000;
                return p;
            }
        }

        public Preferences(Goose a)
        {
            frame = new Bitmap(458, multi ? 706 : 502, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            pet = a;
            Text = "Сакура • Настройки";
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = frame.Size;
            var bounds = a.area;
            Location = new Point(bounds.Left + (bounds.Width - Width) / 2, bounds.Top + (bounds.Height - Height) / 2);
            Shown += delegate
            {
                PaintPanel();
            };
            KeyDown += delegate (object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape)
                    Close();
            };
        }

        void Box(Graphics g, string col, int x, int y, int w, int h, int r = 10)
        {
            using (var b = new SolidBrush(C(col)))
            using (var p = new GraphicsPath())
            {
                p.AddArc(x, y, r * 2, r * 2, 180, 90);
                p.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
                p.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
                p.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
                p.CloseFigure();
                g.FillPath(b, p);
            }
        }

        void Txt(Graphics g, string text, int x, int y, int w, int size = 15, bool bold = false, bool mid = false, string col = "412639")
        {
            using (var b = new SolidBrush(C(col)))
            using (var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var fmt = new StringFormat
            {
                Alignment = mid ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter
            }

            )
                g.DrawString(text, font, b, new RectangleF(x, y, w, 34), fmt);
        }

        public void PaintPanel()
        {
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Box(g, "C7849F", 0, 0, 457, frame.Height - 1, 20);
                Box(g, "FFF8FA", 1, 1, 455, frame.Height - 3, 19);
                Txt(g, "Настройки Сакуры", 21, 15, 365, 22, true);
                Txt(g, "×", 399, 13, 39, 25, false, true);
                for (int i = 0; i < 4; i++)
                {
                    int u = 20 + i * 106;
                    Box(g, i == pet.mode ? "F5CBDB" : "F3E9EF", u, 64, 100, 119, 14);
                    var src = i == 0 ? new Rectangle(0, 0, 313, 313) : i == 1 ? new Rectangle(0, 620, 313, 317) : new Rectangle(0, 0, 313, 295);
                    if (i == 3)
                    {
                        g.DrawImage(solo, new Rectangle(u + 3, 74, 60, 62), new Rectangle(0, 620, 313, 317), GraphicsUnit.Pixel);
                        g.DrawImage(solo, new Rectangle(u + 50, 93, 48, 44), src, GraphicsUnit.Pixel);
                    }
                    else
                        g.DrawImage(i == 0 ? sheet : solo, new Rectangle(u + 10, 69, 80, 80), src, GraphicsUnit.Pixel);
                    Txt(g, new[] { "Вместе", "Сакура", "Гусь", "Врозь" }[i], u, 146, 100, 15, true, true);
                }

                for (int i = 0; i < 3; i++)
                {
                    g.ResetTransform();
                    g.TranslateTransform(0, -52);
                    int v = 248 + 48 * i;
                    Txt(g, new[] { "Скорость, пикс./с", "Темп, кадров/с", "Между прыжками, с" }[i], 20, v, 256, 16);
                    Box(g, "F6DCE7", 277, v, 38, 34);
                    Box(g, "F6DCE7", 400, v, 38, 34);
                    Txt(g, "−", 277, v, 38, 20, true, true);
                    Txt(g, "+", 400, v, 38, 20, true, true);
                    Txt(g, new[] { pet.speed, pet.tempo, pet.delay }[i].ToString(), 315, v, 85, 17, true, true);
                }

                for (int i = 0; i < (multi ? 2 : 1); i++)
                {
                    if (!multi && i == 1)
                        break;
                    int v = 392 + 44 * i;
                    bool on = i == 0 ? pet.climb : pet.roam;
                    Txt(g, i == 0 ? "Прыгать по окнам" : "Переходить между экранами", 20, v, 350, 16);
                    Box(g, on ? "B13C6C" : "A89DA7", 389, v + 4, 49, 26, 13);
                    g.FillEllipse(Brushes.White, on ? 415 : 392, v + 7, 20, 20);
                }

                if (!multi)
                    g.TranslateTransform(0, -44);
                Txt(g, "Лепестки сакуры", 20, 480, 350, 16);
                Box(g, pet.petals ? "B13C6C" : "A89DA7", 407, 484, 28, 27, 6);
                if (pet.petals)
                    Txt(g, "✓", 407, 479, 28, 18, true, true, "FFFFFF");
                if (multi)
                    DrawShares(g);
                g.ResetTransform();
                Box(g, "9E315D", 20, frame.Height - 71, 418, 49, 14);
                Txt(g, "Готово", 20, frame.Height - 64, 418, 17, true, true, "FFFFFF");
            }

            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), b = frame.GetHbitmap(Color.FromArgb(0)), prev = SelectObject(dc, b);
            Point loc = Location, z = Point.Empty;
            Size size = frame.Size;
            int blend = 0x01ff0000;
            UpdateLayeredWindow(Handle, IntPtr.Zero, ref loc, ref size, dc, ref z, 0, ref blend, 2);
            SelectObject(dc, prev);
            DeleteObject(b);
            DeleteDC(dc);
        }

        void DrawShares(Graphics g)
        {
            Txt(g, "Время на экранах", 20, 516, 306, 16, true);
            var m = Monitors();
            if (m.Length < 2)
            {
                Txt(g, "Подключите второй экран", 20, 564, 410);
                return;
            }

            string one = m[0].Bounds.Left > m[1].Bounds.Left ? "справа" : m[0].Bounds.Left < m[1].Bounds.Left ? "слева" : m[0].Bounds.Top < m[1].Bounds.Top ? "сверху" : "снизу";
            string two = one == "справа" ? "слева" : one == "слева" ? "справа" : one == "сверху" ? "снизу" : "сверху";
            bool flip = Reversed();
            Txt(g, flip ? "2 • " + two : "1 • " + one, 103, 545, 115, 13, true);
            Txt(g, flip ? "1 • " + one : "2 • " + two, 335, 545, 104, 13, true, true);
            for (int i = 0; i < 2; i++)
            {
                int cy = 592 + i * 44, v = i == 0 ? pet.girlShare : pet.birdShare;
                if (flip)
                    v = 100 - v;
                Txt(g, i == 0 ? "Сакура" : "Зефир", 20, cy - 17, 94, 15, true);
                Txt(g, v + "%", 106, cy - 17, 55, 14, true, true);
                Txt(g, (100 - v) + "%", 383, cy - 17, 60, 14, true, true);
                Box(g, "E8D6DE", 172, cy - 4, 200, 8, 4);
                int px = 372 - 2 * v;
                if (v < 96)
                    Box(g, "B13C6C", 172, cy - 4, 2 * (100 - v), 8, 4);
                using (var brush = new SolidBrush(C("96294F")))
                    g.FillEllipse(brush, px - 9, cy - 9, 18, 18);
                g.FillEllipse(Brushes.White, px - 4, cy - 4, 8, 8);
            }

            Txt(g, "0% — попасть на экран можно только мышью", 20, 655, 420, 13);
        }

        bool Reversed()
        {
            var m = Monitors();
            return m.Length > 1 && (m[0].Bounds.Left > m[1].Bounds.Left || (m[0].Bounds.Left == m[1].Bounds.Left && m[0].Bounds.Top > m[1].Bounds.Top));
        }

        int slider = -1;
        void Slide(int x)
        {
            int val = Math.Max(0, Math.Min(100, (int)Math.Round((x - 172) / 2.0)));
            if (!Reversed())
                val = 100 - val;
            if (slider == 0)
                pet.girlShare = val;
            else
                pet.birdShare = val;
            PaintPanel();
        }

        Point anchor;
        bool moving;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (slider >= 0 && e.Button == MouseButtons.Left)
            {
                Slide(e.X);
                return;
            }

            if (moving && e.Button == MouseButtons.Left)
                Location = new Point(MousePosition.X - anchor.X, MousePosition.Y - anchor.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            moving = false;
            slider = -1;
            Capture = false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int x = e.X, y = e.Y;
            if (multi && x >= 155 && x <= 389 && (Math.Abs(y - 540) <= 19 || Math.Abs(y - 584) <= 19))
            {
                slider = y < 562 ? 0 : 1;
                Capture = true;
                Slide(x);
                return;
            }

            if (y < 55 && x < 392)
            {
                anchor = e.Location;
                moving = true;
                return;
            }

            if ((y < 56 && x >= 392) || (y >= frame.Height - 71 && y <= frame.Height - 22 && x >= 20 && x <= 438))
            {
                Close();
                return;
            }

            if (x < 20 || x > 438)
                return;
            if (y >= 64 && y <= 183)
                pet.mode = (x - 20) / 106;
            if (y >= 191)
                y += 52;
            if (!multi && y >= 436)
                y += 44;
            if (y >= 248 && y < 392 && (y - 248) % 48 <= 34)
            {
                int sign = x >= 400 ? 1 : x >= 277 && x <= 315 ? -1 : 0;
                switch ((y - 248) / 48)
                {
                    case 0:
                        pet.speed = Math.Max(15, Math.Min(250, pet.speed + 5 * sign));
                        break;
                    case 1:
                        pet.tempo = Math.Max(2, Math.Min(24, pet.tempo + sign));
                        break;
                    case 2:
                        pet.delay = Math.Max(1, Math.Min(60, pet.delay + sign));
                        break;
                }
            }

            if (y >= 392 && y <= 426)
                pet.climb = !pet.climb;
            if (y >= 480 && y <= 514)
                pet.Weather(!pet.petals);
            if (y >= 436 && y <= 470)
                pet.roam = !pet.roam;
            pet.UpdatePair();
            pet.Render();
            PaintPanel();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                frame.Dispose();
            base.Dispose(disposing);
        }
    }

    void Settings()
    {
        StopGame();
        bool old = paused;
        paused = true;
        using (var f = new Preferences(this))
            f.ShowDialog();
        nextTrip = clock + 36;
        wait = delay * 1000;
        try
        {
            File.WriteAllLines(pref, new[] { speed.ToString(), tempo.ToString(), delay.ToString(), mode.ToString(), climb ? "1" : "0", "", roam ? "1" : "0", petals ? "1" : "0", girlShare.ToString(), birdShare.ToString() });
        }
        catch
        {
            MessageBox.Show("Не удалось сохранить настройки.");
        }

        UpdatePair();
        ApplyShare(false);
        if (buddy != null)
            buddy.ApplyShare(false);
        paused = old;
        Render();
    }

    static Bitmap solo = new Bitmap(typeof(Goose).Assembly.GetManifestResourceStream("solo"));
    void DrawSolo(Graphics g)
    {
        bool girl = mode == 1 || mode == 3;
        int r = girl ? 2 : 0;
        int f = (int)anim % 4;
        if (air || drag)
        {
            r++;
            f = drag ? 2 : progress < .12 ? 0 : progress < .36 ? 1 : progress < .82 ? 2 : 3;
        }
        else if (rest > 0)
            f = 1;
        int[] top =
        {
            0,
            304,
            615,
            940
        }, bottom =
        {
            294,
            606,
            937,
            1254
        };
        int[] foot =
        {
            283,
            282,
            280,
            283,
            584,
            578,
            566,
            597,
            935,
            931,
            932,
            933,
            1243,
            1228,
            1190,
            1239
        };
        int[] center =
        {
            159,
            468,
            781,
            1094,
            161,
            471,
            789,
            1090,
            172,
            478,
            789,
            1102,
            163,
            469,
            779,
            1097
        };
        int i = 4 * r + f;
        float scale = girl ? .36f : .37f;
        int left = (int)Math.Round(f * 313.5), right = (int)Math.Round((f + 1) * 313.5);
        float bob = (float)(rest > 0 ? Math.Sin(clock * 2) * .85 : 0);
        g.TranslateTransform(0, bob);
        Tile(g, 22 + i, solo, new RectangleF((left - center[i]) * scale, 48 + (top[r] - foot[i]) * scale, (right - left) * scale, (bottom[r] - top[r]) * scale), new RectangleF(left, top[r], right - left, bottom[r] - top[r]));
    }

    void Jump(Rail a)
    {
        target = a;
        fromX = x;
        fromY = y;
        endX = Math.Max(a.left, Math.Min(a.right, x + dir * 170));
        if (Math.Abs(endX - x) < 45)
            endX = (a.left + a.right) / 2;
        duration = 60 + Math.Sqrt(Math.Abs(endX - x) + Math.Abs(a.top - 48 - y)) * 2.35;
        progress = 0;
        air = true;
        rest = 0;
        wait = (int)(delay * 1000 * (.85 + rand.NextDouble() * .32));
        if (endX != x)
            dir = Math.Sign(endX - x);
    }

    bool OtherFlying()
    {
        var other = leader ?? buddy;
        return Root.mode == 3 && other != null && other.air;
    }

    void Walk()
    {
        angle = 0;
        Budget();
        if (!transfer && (ticks % 8 == 0 || rails.Count == 0 || dropped))
        {
            Scan();
            int idx = rails.FindIndex(a => a.id == target.id && endX >= a.left && endX <= a.right);
            if (idx < 0)
                idx = rails.FindIndex(a => a.id == target.id);
            if (dropped)
            {
                dropped = false;
                int best = 0;
                if (climb)
                    for (int j = 1; j < rails.Count; j++)
                    {
                        var a = rails[j];
                        if (x >= a.left - 35 && x <= a.right + 35 && a.top >= y - 12 && a.top < rails[best].top)
                            best = j;
                    }

                Jump(rails[best]);
                endX = Math.Max(target.left, Math.Min(target.right, x));
            }
            else if (idx < 0 || (!climb && idx != 0))
                Jump(rails[0]);
            else
            {
                target = rails[idx];
                endX = Math.Max(target.left, Math.Min(target.right, endX));
            }

            if (!air && wait <= 0 && climb && rails.Count > 1 && !OtherFlying())
            {
                var choices = rails.FindAll(a => a.id != target.id);
                if (choices.Count > 1 && rand.Next(4) != 0)
                    choices.RemoveAll(a => a.id == IntPtr.Zero);
                Jump(choices[rand.Next(choices.Count)]);
            }
        }

        if (air)
        {
            progress = Math.Min(1, progress + dt * 60 / duration);
            double t = progress * progress * (3 - 2 * progress);
            Fly(progress);
            phase += .33;
            if (t >= 1)
            {
                air = false;
                rest = rand.Next(25, 62);
                if (transfer)
                {
                    transfer = false;
                    area = destination;
                    PlanStay();
                    rails.Clear();
                    if (x <= area.Left + 75)
                        dir = 1;
                    if (x >= area.Right - 75)
                        dir = -1;
                };
            }

            return;
        }

        wait -= (int)Math.Round(dt * 1000);
        y = target.top - 48;
        x = Math.Max(target.left, Math.Min(target.right, x));
        if (rest > 0)
        {
            rest--;
            phase = 0;
            return;
        }

        if (x >= target.right)
            dir = -1;
        if (x <= target.left)
            dir = 1;
        x = Math.Max(target.left, Math.Min(target.right, x + dir * speed * dt));
        endX = x;
        phase += tempo * dt * Math.PI / 4;
        anim += tempo * dt;
    }

    double dt = .016, clock;
    System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
    void Step()
    {
        dt = Math.Max(.001, Math.Min(.05, elapsed.Elapsed.TotalSeconds));
        elapsed.Restart();
        clock += dt;
        if (paused && !drag)
            return;
        ticks++;
        if (spin > 0)
            spin--;
        if (ticks % 40 == 0 && !drag && Monitors().Length == 1 && (area != Monitors()[0].WorkingArea || transfer && destination != Monitors()[0].WorkingArea))
        {
            Root.StopGame();
            area = Monitors()[0].WorkingArea;
            air = transfer = false;
            rails.Clear();
            target = new Rail();
            x = area.Left + area.Width * .5;
            y = area.Bottom - 48;
        }

        if (drag)
        {
            Point p = MousePosition;
            area = Screen.FromPoint(p).WorkingArea;
            double dx = p.X - last.X, dy = p.Y - last.Y;
            if (dx * vx + dy * vy < -30)
                shake += 35;
            shake = Math.Max(0, shake - 1);
            if (shake > 60)
                spin = 145;
            vx = .5 * vx + .5 * dx;
            vy = .5 * vy + .5 * dy;
            x += dx;
            y += dy;
            last = p;
            angle = Limit(-vx * 2, 50);
        }
        else
        {
            if (!transfer && Root.scene != 1 && (!area.Contains((int)x, (int)y) || ticks % 45 == 0))
                area = Screen.FromPoint(new Point((int)x, (int)y)).WorkingArea;
            if (Root.scene == 0)
                Walk();
        }

        if (Root.scene != 1 && !transfer && !drag)
        {
            x = Math.Max(area.Left + 54, Math.Min(area.Right - 54, x));
            y = Math.Max(area.Top + 72, Math.Min(area.Bottom - 48, y));
        }

        if (drag)
            phase += .55;
    }

    static Color C(string s)
    {
        return ColorTranslator.FromHtml("#" + s);
    }

    static Bitmap sheet = new Bitmap(typeof(Goose).Assembly.GetManifestResourceStream("atlas"));
    // Rasterize each atlas cell once, at display size. The cache is shared by the two pets.
    static readonly Bitmap[] tiles = new Bitmap[61];
    static void Tile(Graphics g, int key, Bitmap image, RectangleF dest, RectangleF src)
    {
        Bitmap t = tiles[key];
        if (t == null)
        {
            t = new Bitmap(152, 152, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var c = Graphics.FromImage(t))
            {
                c.InterpolationMode = InterpolationMode.HighQualityBicubic;
                c.TranslateTransform(76, 76);
                c.DrawImage(image, dest, src, GraphicsUnit.Pixel);
            }

            tiles[key] = t;
        }

        g.DrawImage(t, -76, -76, 152, 152);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DibInfo
    {
        public int bytes, width, height;
        public ushort planes, bits;
        public int compression, size, x, y, used, important;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr dc, ref DibInfo info, uint usage, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")]
    static extern bool GdiFlush();
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    IntPtr bufferDC, bitmapHandle, previousBitmap;
    Bitmap canvas;
    void EnsureBuffer()
    {
        if (canvas != null)
            return;
        DibInfo info = new DibInfo
        {
            bytes = 40,
            width = 152,
            height = -152,
            planes = 1,
            bits = 32
        };
        bufferDC = CreateCompatibleDC(IntPtr.Zero);
        IntPtr pixels;
        bitmapHandle = CreateDIBSection(bufferDC, ref info, 0, out pixels, IntPtr.Zero, 0);
        if (pixels == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception();
        previousBitmap = SelectObject(bufferDC, bitmapHandle);
        canvas = new Bitmap(152, 152, 608, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, pixels);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop();
            timer.Dispose();
            if (buddy != null && !buddy.IsDisposed)
                buddy.Dispose();
            if (canvas != null)
            {
                canvas.Dispose();
                canvas = null;
                SelectObject(bufferDC, previousBitmap);
                DeleteObject(bitmapHandle);
                DeleteDC(bufferDC);
            }
        }

        base.Dispose(disposing);
    }

    int lastFrame = -1;
    Point lastPoint;
    int FrameKey()
    {
        if (drag || spin > 0 || angle != 0 || pose == 20 || pose >= 10 && pose <= 13)
            return -1;
        int cell = pose >= 0 ? 32 + pose : air ? 16 + (progress < .12 ? 0 : progress < .13 ? 1 : progress < .36 ? 2 : progress < .37 ? 3 : progress < .82 ? 4 : progress < .84 ? 5 : 6) : rest > 0 ? 8 + (int)Math.Round(Math.Sin(clock * 2) * 2) : (int)anim % 4;
        return (mode * 2 + (dir == 1 ? 1 : 0)) * 100 + cell;
    }

    void Present()
    {
        if (!Visible || IsDisposed)
            return;
        var p = new Point((int)x - 76, (int)y - 76);
        int key = FrameKey();
        if (key != -1 && key == lastFrame)
        {
            if (p != lastPoint && SetWindowPos(Handle, IntPtr.Zero, p.X, p.Y, 0, 0, 0x15))
                lastPoint = p;
            return;
        }

        Render();
    }

    [DllImport("user32.dll")]
    static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dc, ref Point p, ref Size size, IntPtr src, ref Point offset, int key, ref int blend, int flags);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr dc);
    void Render()
    {
        EnsureBuffer();
        lastFrame = FrameKey();
        GdiFlush();
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TranslateTransform(76, 76);
            g.RotateTransform((float)(angle * .48 + (spin > 0 ? Math.Sin(clock * 8) * 6 : 0)));
            g.ScaleTransform(dir, 1);
            if (drag && mode == 2)
            {
                double elapsedHeld = clock - held;
                DrawEmote(g, elapsedHeld < .5 ? 0 : ((elapsedHeld - .5) % 2.3 < 1.35 ? 1 : 2));
            }
            else if (pose >= 30)
                DrawEmote(g, pose - 27);
            else if (drag && (mode == 1 || mode == 3))
                DrawPose(g, (clock - held) % 2.4 < .9 ? 0 : 1);
            else if (pose >= 10)
                Extra(g, pose - 10);
            else if (pose >= 0)
                DrawPose(g, pose);
            else if (mode != 0)
                DrawSolo(g);
            else
            {
                int f = rest > 0 ? 0 : (int)anim % 4, row = mode == 0 ? 0 : mode == 1 ? 3 : 2;
                if (air || drag)
                {
                    if (row == 0)
                    {
                        row = 1;
                        f = drag ? 2 : progress < .13 ? 0 : progress < .37 ? 1 : progress < .84 ? 2 : 3;
                    }
                    else
                        f = 1;
                }

                int[] bottom =
                {
                    313,
                    625,
                    892,
                    1254
                };
                int[] top =
                {
                    0,
                    314,
                    637,
                    928
                };
                int[] foot =
                {
                    310,
                    311,
                    308,
                    310,
                    621,
                    604,
                    586,
                    623,
                    889,
                    888,
                    888,
                    889,
                    1251,
                    1251,
                    1251,
                    1251
                };
                int[] center =
                {
                    165,
                    479,
                    792,
                    1105,
                    167,
                    478,
                    785,
                    1105,
                    158,
                    470,
                    780,
                    1091,
                    144,
                    460,
                    765,
                    1079
                };
                int i = row * 4 + f;
                float scale = row == 2 ? .345f : row == 3 ? .35f : .374f;
                float bob = (float)(rest > 0 ? Math.Sin(clock * 2) * .9 : 0);
                int left = (int)Math.Round(f * 313.5), right = (int)Math.Round((f + 1) * 313.5);
                g.TranslateTransform(0, bob);
                Tile(g, 38 + i, sheet, new RectangleF((left - center[i]) * scale, 48 + (top[row] - foot[i]) * scale, (right - left) * scale, (bottom[row] - top[row]) * scale), new RectangleF(left, top[row], right - left, bottom[row] - top[row]));
            }
        }

        Point p = new Point((int)x - 76, (int)y - 76), zero = Point.Empty;
        Size size = canvas.Size;
        int blend = 0x01ff0000;
        if (UpdateLayeredWindow(Handle, IntPtr.Zero, ref p, ref size, bufferDC, ref zero, 0, ref blend, 2))
            lastPoint = p;
        else
            lastFrame = -1;
    }

    [STAThread]
    static void Main()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        var app = new Goose();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--duo") >= 0)
            app.mode = 3;
        bool first;
        using (var gate = new System.Threading.Mutex(true, "Local\\SakuraBloomDesktopPet", out first))
        {
            if (first)
                Application.Run(app);
        }
    }
}
