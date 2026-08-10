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
            BackColor = Color.Black;
            TransparencyKey = Color.Black;   // pixels left this colour show the desktop through
            ClientSize = new Size(ToastArt.Width, ToastArt.Height);
            DoubleBuffered = true;

            Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(workingArea.Right - Width - 24, workingArea.Bottom - Height - 24);

            animationTimer = new System.Windows.Forms.Timer { Interval = FrameIntervalMs };
            animationTimer.Tick += OnTick;
        }

        public static void ShowFor(string message)
        {
            var popup = new ToastPopup(message);
            popup.Show();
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
            ToastArt.Draw(e.Graphics, Color.Black, elapsedMs / (double)TotalDurationMs, message);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            animationTimer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
