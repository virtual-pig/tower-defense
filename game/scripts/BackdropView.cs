using Godot;

namespace TowerDefense.Game;

/// <summary>
/// A quiet, dark grass backdrop behind the bright arena canvas.  It uses the
/// same 16 px grass texture when the local art is available and otherwise
/// falls back to a flat, dark pine colour with a few pixel specks.
/// </summary>
public partial class BackdropView : Control
{
    public PixelArt? Art { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Palette.Background);

        var grass = Art?.Get("ground_grass_3");
        if (grass is not null)
        {
            var tint = new Color(0.26f, 0.34f, 0.25f, 1f);
            for (var y = 0; y < Size.Y; y += 48)
            {
                for (var x = 0; x < Size.X; x += 48)
                    DrawTextureRect(grass, new Rect2(x, y, 48, 48), false, tint);
            }
            // Darken the tiled ground so the arena and parchment panel pop.
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.025f, 0.07f, 0.05f, 0.68f));
        }
        else
        {
            // Deterministic pixel flecks, no random state needed.
            for (var i = 0; i < 120; i++)
            {
                var x = (i * 197 + 31) % Mathf.Max(1, (int)Size.X);
                var y = (i * 113 + 17) % Mathf.Max(1, (int)Size.Y);
                DrawRect(new Rect2(x, y, 3, 3), new Color(0.14f, 0.22f, 0.16f, 0.40f));
            }
        }

        // A faint top highlight gives the page a framed, pixel-panel feel.
        DrawRect(new Rect2(0, 0, Size.X, 2), new Color(0.62f, 0.50f, 0.27f, 0.14f));
        DrawRect(new Rect2(0, Size.Y - 3, Size.X, 3), new Color(0.02f, 0.05f, 0.035f, 0.65f));
    }
}
