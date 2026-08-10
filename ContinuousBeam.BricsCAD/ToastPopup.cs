using System;
using System.Drawing;
using System.Windows.Forms;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// A borderless, click-through-free popup that shows <see cref="ToastArt"/> for about two
    /// seconds after CBEAMCALC finishes drawing, then closes itself. Non-modal: BricsCAD's own
    /// message loop keeps pumping while it's up, so it never blocks the command.
    /// </summary>
    internal sealed class ToastPopup : Form
    {
        private const int FrameIntervalMs = 40;
        private const int TotalDurationMs = 2000;

        private readonly System.Windows.Forms.Timer animationTimer;
        private readonly string message;
        private int elapsedMs;

        private ToastPopup(string message)
        {
            this.message = message;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            // A plain opaque card, not a colour-keyed "transparent" window: TransparencyKey is a
            // known source of blank/invisible popups on some GPU drivers and remote-desktop
            // sessions. ToastArt already paints this same colour as its own background, so
            // dropping the transparency trick changes nothing visually.
            BackColor = Color.FromArgb(24, 24, 28);
            ClientSize = new Size(ToastArt.Width, ToastArt.Height);
            DoubleBuffered = true;

            // The monitor under the cursor, not always Screen.PrimaryScreen: on a multi-monitor
            // setup a popup on the "primary" screen while the user works on a secondary one is
            // as good as invisible.
            Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(workingArea.Right - Width - 24, workingArea.Bottom - Height - 24);

            animationTimer = new System.Windows.Forms.Timer { Interval = FrameIntervalMs };
            animationTimer.Tick += OnTick;
        }

        public static void ShowFor(string message)
        {
            var popup = new ToastPopup(message);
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
            ToastArt.Draw(e.Graphics, BackColor, elapsedMs / (double)TotalDurationMs, message);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            animationTimer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
