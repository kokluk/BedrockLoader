using System.Drawing.Drawing2D;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    static readonly (string Id, string English, string Turkish, Color Color)[] MaterialColors =
    {
        ("Lavender", "Lavender", "Lavanta", Color.FromArgb(190, 170, 255)),
        ("Rose", "Rose", "Gül", Color.FromArgb(246, 177, 200)),
        ("Peach", "Peach", "Şeftali", Color.FromArgb(255, 190, 160)),
        ("Sand", "Sand", "Kum", Color.FromArgb(231, 208, 157)),
        ("Sage", "Sage", "Adaçayı", Color.FromArgb(185, 210, 163)),
        ("Mint", "Mint", "Nane", Color.FromArgb(157, 221, 196)),
        ("Sky", "Sky", "Gökyüzü", Color.FromArgb(162, 205, 247)),
        ("Slate", "Slate", "Taş", Color.FromArgb(190, 199, 218))
    };
    static readonly (string Id, string English, string Turkish, Color Color)[] BasicColors =
    [
        ("Red", "Red", "Kırmızı", Color.FromArgb(255, 91, 107)),
        ("Blue", "Blue", "Mavi", Color.FromArgb(90, 157, 255)),
        ("Yellow", "Yellow", "Sarı", Color.FromArgb(249, 209, 80)),
        ("Green", "Green", "Yeşil", Color.FromArgb(79, 205, 145))
    ];

    // Theme choices are hidden for now, but saved values stay valid for backups and a later return.
    static readonly string[] ThemeChoices = ["Midnight", "Purple", "Green", "Yellow", "Red", "AMOLED", "Material You"];

    static bool IsAccentColor(string id) => MaterialColors.Concat(BasicColors).Any(color => color.Id == id);
    sealed class MaterialColorButton : AnimatedRoundButton
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color SwatchColor { get; init; }
        bool selected;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsSelected { get => selected; set { selected = value; AccessibleDescription = value ? "✓" : ""; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!IsSelected) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            SoftIcons.Draw(e.Graphics, "check-mark", new RectangleF((Width - S(20)) / 2f, (Height - S(20)) / 2f, S(20), S(20)), ForeColor);
        }
    }
}
