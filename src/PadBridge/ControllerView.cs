using System.Drawing.Drawing2D;
using PadBridge.Core;

namespace PadBridge;

/// <summary>
/// Live picture of the virtual controller: sticks with position dots, LT/RT bars, and buttons that light up.
/// Drawn on a 400x240 design grid scaled to fit the control.
/// </summary>
internal sealed class ControllerView : Control
{
    private const float DesignW = 400f, DesignH = 240f;

    private static readonly Color Background = Color.FromArgb(32, 34, 40);
    private static readonly Color BodyColor = Color.FromArgb(52, 55, 64);
    private static readonly Color IdleColor = Color.FromArgb(78, 82, 94);
    private static readonly Color LitColor = Color.FromArgb(255, 200, 60);
    private static readonly Color TextColor = Color.FromArgb(225, 228, 235);
    private static readonly Color DimText = Color.FromArgb(150, 155, 165);

    private static readonly StringFormat Centered = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
    private static readonly StringFormat TopCentered = new() { Alignment = StringAlignment.Center };

    private GamepadState _state;
    private bool _active;

    public ControllerView()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        BackColor = Background;
        MinimumSize = new Size(200, 120);
    }

    /// <summary>Report to display. Repaints only when it changes.</summary>
    public GamepadState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            Invalidate();
        }
    }

    /// <summary>When false the picture is drawn dimmed (emulation not sending right now).</summary>
    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        float scale = Math.Min(ClientSize.Width / DesignW, ClientSize.Height / DesignH);
        if (scale <= 0) return;
        g.TranslateTransform((ClientSize.Width - DesignW * scale) / 2f, (ClientSize.Height - DesignH * scale) / 2f);
        g.ScaleTransform(scale, scale);

        var s = _state;
        using var font = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", 7.5f, FontStyle.Regular, GraphicsUnit.Pixel);

        // Body silhouette
        using (var body = new SolidBrush(BodyColor))
        using (var bar = RoundedRect(30, 52, 340, 120, 50))
        {
            g.FillPath(body, bar);
            g.FillEllipse(body, 25, 110, 120, 125);
            g.FillEllipse(body, 255, 110, 120, 125);
        }

        // Triggers
        DrawTrigger(g, font, new RectangleF(20, 6, 110, 16), s.LeftTrigger, "LT");
        DrawTrigger(g, font, new RectangleF(270, 6, 110, 16), s.RightTrigger, "RT");

        // Shoulders
        DrawPill(g, font, new RectangleF(30, 28, 100, 18), Has(s, PadButtons.LeftShoulder), "LB");
        DrawPill(g, font, new RectangleF(270, 28, 100, 18), Has(s, PadButtons.RightShoulder), "RB");

        // Sticks (left upper-left, right lower-right like an Xbox pad)
        DrawStick(g, small, new PointF(95, 105), 36, s.LeftX, s.LeftY, Has(s, PadButtons.LeftThumb), "L3");
        DrawStick(g, small, new PointF(255, 180), 32, s.RightX, s.RightY, Has(s, PadButtons.RightThumb), "R3");

        // D-pad
        DrawDPad(g, new PointF(145, 180), s);

        // Menu buttons
        DrawPill(g, small, new RectangleF(160, 92, 30, 14), Has(s, PadButtons.Back), "Back");
        DrawPill(g, small, new RectangleF(210, 92, 30, 14), Has(s, PadButtons.Start), "Start");
        DrawCircleButton(g, small, new PointF(200, 68), 12, Has(s, PadButtons.Guide), "Xbox", Color.FromArgb(120, 200, 120));

        // Face buttons
        var face = new PointF(310, 105);
        DrawCircleButton(g, font, new PointF(face.X, face.Y - 26), 12, Has(s, PadButtons.Y), "Y", Color.FromArgb(240, 200, 40));
        DrawCircleButton(g, font, new PointF(face.X - 26, face.Y), 12, Has(s, PadButtons.X), "X", Color.FromArgb(60, 140, 240));
        DrawCircleButton(g, font, new PointF(face.X + 26, face.Y), 12, Has(s, PadButtons.B), "B", Color.FromArgb(230, 70, 60));
        DrawCircleButton(g, font, new PointF(face.X, face.Y + 26), 12, Has(s, PadButtons.A), "A", Color.FromArgb(80, 190, 80));

        if (!_active)
        {
            using var veil = new SolidBrush(Color.FromArgb(120, Background));
            g.FillRectangle(veil, 0, 0, DesignW, DesignH);
            using var tb = new SolidBrush(DimText);
            using var big = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
                g.DrawString("Đang tạm dừng", big, tb, new RectangleF(0, 200, DesignW, 30), Centered);
        }
    }

    private static bool Has(GamepadState s, PadButtons b) => (s.Buttons & b) != 0;

    private static void DrawTrigger(Graphics g, Font font, RectangleF r, byte value, string label)
    {
        using (var idle = new SolidBrush(IdleColor))
            g.FillRectangle(idle, r);
        if (value > 0)
        {
            using var lit = new SolidBrush(LitColor);
            g.FillRectangle(lit, r.X, r.Y, r.Width * value / 255f, r.Height);
        }
        using var text = new SolidBrush(value > 0 ? Color.Black : TextColor);
        g.DrawString(label, font, text, r, Centered);
    }

    private static void DrawPill(Graphics g, Font font, RectangleF r, bool lit, string label)
    {
        using var path = RoundedRect(r.X, r.Y, r.Width, r.Height, r.Height / 2f);
        using (var fill = new SolidBrush(lit ? LitColor : IdleColor))
            g.FillPath(fill, path);
        using var text = new SolidBrush(lit ? Color.Black : TextColor);
        g.DrawString(label, font, text, r, Centered);
    }

    private static void DrawCircleButton(Graphics g, Font font, PointF c, float r, bool lit, string label, Color color)
    {
        var rect = new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r);
        Color fillColor = lit ? color : Color.FromArgb(255, IdleColor);
        using (var fill = new SolidBrush(fillColor))
            g.FillEllipse(fill, rect);
        using (var ring = new Pen(lit ? Color.White : Color.FromArgb(110, color), 1.5f))
            g.DrawEllipse(ring, rect);
        using var text = new SolidBrush(lit ? Color.Black : color);
        g.DrawString(label, font, text, rect, Centered);
    }

    private static void DrawStick(Graphics g, Font font, PointF c, float r, short x, short y, bool clicked, string label)
    {
        var outer = new RectangleF(c.X - r, c.Y - r, 2 * r, 2 * r);
        using (var fill = new SolidBrush(clicked ? Color.FromArgb(120, LitColor) : Color.FromArgb(40, 42, 50)))
            g.FillEllipse(fill, outer);
        using (var ring = new Pen(IdleColor, 2f))
            g.DrawEllipse(ring, outer);
        using (var cross = new Pen(Color.FromArgb(70, 74, 86), 1f))
        {
            g.DrawLine(cross, c.X - r, c.Y, c.X + r, c.Y);
            g.DrawLine(cross, c.X, c.Y - r, c.X, c.Y + r);
        }

        float fx = x / 32767f, fy = y / 32767f;
        float len = MathF.Sqrt(fx * fx + fy * fy);
        var dot = new PointF(c.X + fx * (r - 6), c.Y - fy * (r - 6)); // stick +Y is up, screen +Y is down
        bool moving = len > 0.02f;
        if (moving)
        {
            using var line = new Pen(Color.FromArgb(160, LitColor), 2f);
            g.DrawLine(line, c, dot);
        }
        float dr = 7f;
        using (var dotBrush = new SolidBrush(moving ? LitColor : TextColor))
            g.FillEllipse(dotBrush, dot.X - dr, dot.Y - dr, 2 * dr, 2 * dr);

        using var text = new SolidBrush(clicked ? LitColor : DimText);
        g.DrawString(label, font, text, new RectangleF(c.X - 20, c.Y + r + 2, 40, 12), TopCentered);
    }

    private static void DrawDPad(Graphics g, PointF c, GamepadState s)
    {
        const float arm = 14f, w = 13f;
        DrawDPadArm(g, new RectangleF(c.X - w / 2, c.Y - w / 2 - arm, w, arm), Has(s, PadButtons.DPadUp));
        DrawDPadArm(g, new RectangleF(c.X - w / 2, c.Y + w / 2, w, arm), Has(s, PadButtons.DPadDown));
        DrawDPadArm(g, new RectangleF(c.X - w / 2 - arm, c.Y - w / 2, arm, w), Has(s, PadButtons.DPadLeft));
        DrawDPadArm(g, new RectangleF(c.X + w / 2, c.Y - w / 2, arm, w), Has(s, PadButtons.DPadRight));
        using var center = new SolidBrush(IdleColor);
        g.FillRectangle(center, c.X - w / 2, c.Y - w / 2, w, w);
    }

    private static void DrawDPadArm(Graphics g, RectangleF r, bool lit)
    {
        using var fill = new SolidBrush(lit ? LitColor : IdleColor);
        g.FillRectangle(fill, r);
    }

    private static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = Math.Min(r * 2, Math.Min(w, h));
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
