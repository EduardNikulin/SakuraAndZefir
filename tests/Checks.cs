using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class PetTest
{
    [STAThread]
    static void Main()
    {
        Goose.Check();
    }
}

partial class Goose
{
    static bool singleScreen;
    static void Expect(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine("OK  " + description);
    }

    public static void Check()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        singleScreen = true;
        using (var a = new Goose())
        {
            a.timer.Stop();
            a.mode = 3;
            a.petals = false;
            a.roam = true;
            a.girlShare = 0;
            a.birdShare = 100;
            var b = a.buddy = new Goose(a);
            b.timer.Stop();
            Rectangle desktop = Screen.PrimaryScreen.WorkingArea;
            a.area = b.area = desktop;
            a.ApplyShare(true);
            b.ApplyShare(true);
            Expect(a.Weight(desktop) == 100 && b.Weight(desktop) == 100, "Single monitor overrides both saved weights");
            a.nextTrip = b.nextTrip = -1;
            a.Budget();
            b.Budget();
            Expect(!a.transfer && !b.transfer, "No automatic screen transfers");
            using (var panel = new Preferences(a))
            {
                panel.PaintPanel();
                Expect(panel.frame.Height == 502, "Compact single-monitor preferences");
                panel.frame.Save("bin/settings-single.png");
            }
            a.x = desktop.Right - 90;
            b.x = desktop.Left + 70;
            a.y = b.y = desktop.Bottom - 48;
            a.dt = b.dt = .025;
            var seen = new HashSet<int>();
            using (var img = new Bitmap(456,304))
            using (var g = Graphics.FromImage(img))
            {
                g.Clear(Color.FromArgb(53,37,56));
                for (int i=0; i<3; i++)
                {
                    b.drag = true;
                    b.clock = new[]{.1,1.0,2.1}[i];
                    b.Render();
                    g.DrawImageUnscaled(b.canvas,152*i,0);
                }
                b.drag = false;
                for (int meal=0; meal<3; meal++)
                {
                    a.StartGame(true);
                    double laughing=0, recovering=0;
                    for (int n=0; n<2100 && a.scene!=0; n++)
                    {
                        a.clock+=a.dt;
                        b.clock+=b.dt;
                        a.ticks++;
                        a.PairStep();
                        if (a.scene==1 && a.pose>=30 && seen.Add(a.pose))
                        {
                            a.Render();
                            g.DrawImageUnscaled(a.canvas,152*(a.pose-30),152);
                        }
                        if (a.scene==4)
                        {
                            recovering+=a.dt;
                            if(a.pose>=14 && a.pose<=17) laughing+=a.dt;
                        }
                    }
                    Expect(a.scene==0 && a.meals==(meal+1)%3, "Feeding completed " + (meal+1));
                    if(meal==2) Expect(Math.Abs(laughing-3)<.05 && Math.Abs(recovering-10)<.05, "Laughter and recovery times");
                }
                Expect(seen.Count==3, "All three waiting poses before feeding");
                img.Save("bin/emotes.png");
            }
            a.StartGame(false);
            for (int n=0;n<2000 && a.scene!=0;n++) a.PairStep();
            Expect(a.scene==0 && a.pose==-1 && b.pose==-1,"Chase returns both pets to walking");
            singleScreen=false;
            using (var panel = new Preferences(a))
            {
                panel.PaintPanel();
                panel.frame.Save("bin/settings.png");
            }
            if(Monitors().Length>1)
            {
                a.ApplyShare(true);
                b.ApplyShare(true);
                Expect(a.area!=b.area && !a.CanMeet(b.area) && !a.CanMeet(a.area),"Opposite zero-percent locks");
            }
        }
    }
}
