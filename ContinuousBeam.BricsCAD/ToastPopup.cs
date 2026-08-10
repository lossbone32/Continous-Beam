using System;
using System.Drawing;
using System.Windows.Forms;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// A borderless, click-through-free popup that shows a random pixel-art celebration — toast,
    /// confetti or an explosion — for about two seconds after CBEAMCALC finishes drawing, then
    /// closes itself. Non-modal: BricsCAD's own message loop keeps pumping while it's up, so it
    /// never blocks the command.
    /// </summary>
    internal sealed class ToastPopup : Form
    {
        private const int FrameIntervalMs = 40;
        private const int TotalDurationMs = 2000;
        private const int CanvasWidth = 380;
        private const int CanvasHeight = 320;

        private static readonly Action<Graphics, Color, double, string>[] Scenes =
        {
            ToastArt.Draw, ConfettiArt.Draw, ExplosionArt.Draw
        };

        private readonly System.Windows.Forms.Timer animationTimer;
        private readonly string message;
        private readonly Action<Graphics, Color, double, string> scene;
        private int elapsedMs;

        private ToastPopup(string message, Action<Graphics, Color, double, string> scene)
        {
            this.message = message;
            this.scene = scene;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            // Colour-keyed transparency: every scene clears to this exact colour first, so only
            // the actual toaster/confetti/explosion pixels and text paint over the CAD viewport —
            // no dark card behind them.
            BackColor = Color.FromArgb(24, 24, 28);
            TransparencyKey = BackColor;
            ClientSize = new Size(CanvasWidth, CanvasHeight);
            DoubleBuffered = true;

            // The monitor under the cursor, not always Screen.PrimaryScreen: on a multi-monitor
            // setup a popup on the "primary" screen while the user works on a secondary one is
            // as good as invisible. Centered, not tucked in a corner, so it's easy to notice.
            Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(workingArea.Left + (workingArea.Width - Width) / 2,
                                  workingArea.Top + (workingArea.Height - Height) / 2);

            animationTimer = new System.Windows.Forms.Timer { Interval = FrameIntervalMs };
            animationTimer.Tick += OnTick;
        }

        public static void ShowFor(string message)
        {
            Action<Graphics, Color, double, string> scene = Scenes[Random.Shared.Next(Scenes.Length)];
            var popup = new ToastPopup(message, scene);
            popup.Show();
            popup.Activate();
            popup.Refresh();
            // Nudges the message pump so the first frame paints immediately instead of waiting
            // for BricsCAD's own idle cycle to get around to it.
            Application.DoEvents();
            popup.animationTimer.Start();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            elapsedMs += FrameIntervalMs;
            if (elapsedMs >= TotalDurationMs)
            {
                animationTimer.Stop();
                Close();
                return;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            scene(e.Graphics, BackColor, elapsedMs / (double)TotalDurationMs, message);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            animationTimer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
