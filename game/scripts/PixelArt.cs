using Godot;
using System.IO;

namespace TowerDefense.Game;

/// <summary>
/// Loads the bundled CC0 runtime sprites and the open-source pixel font straight
/// from disk.  PNG files are intentionally not imported as Godot resources, so
/// cloning the repository and building the game is enough to see the pixel-art
/// presentation.  If the art files are removed, <see cref="HasBoardArt"/> is
/// false and ArenaView falls back to its original vector presentation.
/// </summary>
public sealed class PixelArt
{
    private const string RuntimeFolder = "art/cc0/pixel_art/";
    private const string OriginalFolder = "art/original/";

    private static readonly string[] RuntimeNames =
    {
        "ground_grass_0", "ground_grass_1", "ground_grass_2", "ground_grass_3",
        "ground_dirt_0", "ground_dirt_1",
        "ground_stone_0", "ground_stone_1", "ground_stone_2", "ground_stone_3",
        "keep", "fence", "wall_stone", "wall_iron",
        "tree_broad", "tree_round", "tree_pine", "tree_small", "rock",
        "barrel", "crate", "flowers", "fire", "torch",
        "tower_wood_idle", "tower_stone_idle", "tower_iron_idle",
        "archer_idle", "archer_attack",
        "spear_wood_idle", "spear_wood_attack", "spear_stone_idle", "spear_stone_attack",
        "spear_iron_idle", "spear_iron_attack",
        "goblin_s_walk", "goblin_s_attack", "goblin_d_walk", "goblin_d_attack",
        "goblin_u_walk", "goblin_u_attack",
        "orc_s_walk", "orc_s_attack", "orc_d_walk", "orc_d_attack",
        "orc_u_walk", "orc_u_attack",
        "shaman_s_walk", "shaman_s_attack", "shaman_d_walk", "shaman_d_attack",
        "shaman_u_walk", "shaman_u_attack",
        "bomber_s_walk", "bomber_s_attack", "bomber_d_walk", "bomber_d_attack",
        "bomber_u_walk", "bomber_u_attack",
        "standard_s_walk", "standard_s_attack", "standard_d_walk", "standard_d_attack",
        "standard_u_walk", "standard_u_attack",
        "boss_s_walk", "boss_s_attack", "boss_d_walk", "boss_d_attack",
        "boss_u_walk", "boss_u_attack",
        "catapult_s_walk", "catapult_s_attack", "catapult_d_walk", "catapult_d_attack",
        "catapult_u_walk", "catapult_u_attack",
        "ram_s_walk", "ram_s_attack", "ram_d_walk", "ram_d_attack",
        "ram_u_walk", "ram_u_attack",
        "flag_red",
        "icon_wall_wood", "icon_wall_stone", "icon_spear_wood", "icon_spear_stone",
        "icon_bow_wood", "icon_bow_stone", "icon_bow_iron",
        "icon_wall_iron", "icon_spear_iron",
        "icon_enemy_raider", "icon_enemy_shield", "icon_enemy_torch", "icon_enemy_engineer",
        "icon_enemy_catapult", "icon_enemy_ram", "icon_enemy_standard_bearer",
        "icon_enemy_boss_vanguard",
    };

    private static readonly string[] CoreBoardNames =
    {
        "ground_grass_0", "ground_grass_1", "ground_grass_2", "ground_grass_3",
        "ground_dirt_0", "ground_dirt_1",
        "ground_stone_0", "ground_stone_1", "ground_stone_2", "ground_stone_3",
        "keep", "fence", "wall_stone", "wall_iron",
        "tower_wood_idle", "tower_stone_idle", "tower_iron_idle",
        "archer_idle", "archer_attack",
        "spear_wood_idle", "spear_wood_attack", "spear_stone_idle", "spear_stone_attack",
        "spear_iron_idle", "spear_iron_attack",
        "goblin_s_walk", "goblin_s_attack", "goblin_d_walk", "goblin_d_attack",
        "goblin_u_walk", "goblin_u_attack",
        "standard_s_walk", "standard_s_attack", "standard_d_walk", "standard_d_attack",
        "standard_u_walk", "standard_u_attack",
        "boss_s_walk", "boss_s_attack", "boss_d_walk", "boss_d_attack",
        "boss_u_walk", "boss_u_attack",
        "catapult_s_walk", "catapult_s_attack", "catapult_d_walk", "catapult_d_attack",
        "catapult_u_walk", "catapult_u_attack",
        "ram_s_walk", "ram_s_attack", "ram_d_walk", "ram_d_attack",
        "ram_u_walk", "ram_u_attack",
        "flag_red",
    };

    private static readonly Dictionary<string, string> IconFiles = new()
    {
        ["wall_wood"] = "icon_wall_wood",
        ["wall_stone"] = "icon_wall_stone",
        ["spear_wood"] = "icon_spear_wood",
        ["spear_stone"] = "icon_spear_stone",
        ["bow_wood"] = "icon_bow_wood",
        ["bow_stone"] = "icon_bow_stone",
        ["wall_iron"] = "icon_wall_iron",
        ["spear_iron"] = "icon_spear_iron",
        ["bow_iron"] = "icon_bow_iron",
        ["raider"] = "icon_enemy_raider",
        ["shield"] = "icon_enemy_shield",
        ["torch"] = "icon_enemy_torch",
        ["engineer"] = "icon_enemy_engineer",
        ["catapult"] = "icon_enemy_catapult",
        ["ram"] = "icon_enemy_ram",
        ["standard_bearer"] = "icon_enemy_standard_bearer",
        ["boss_vanguard"] = "icon_enemy_boss_vanguard",
    };

    private readonly string _projectRoot;
    private readonly Dictionary<string, Texture2D> _textures = new();
    private readonly Dictionary<string, Texture2D> _whiteTextures = new();
    private FontFile? _pixelFont;

    public PixelArt()
    {
        _projectRoot = ProjectSettings.GlobalizePath("res://");
        LoadTextures();
    }

    public bool HasBoardArt { get; private set; }
    public bool HasExternalArt { get; private set; }
    public bool HasPixelFont => _pixelFont is not null;
    public Font? PixelFont => _pixelFont;

    public Texture2D? Crystal => Original("crystal_core.png");
    public Texture2D? CoinIcon => Original("icon_coin.png");
    public Texture2D? HeartIcon => Original("icon_heart.png");
    public Texture2D? ShieldIcon => Original("icon_shield.png");

    public Texture2D? Get(string name)
    {
        lock (_textures)
            return _textures.TryGetValue(name, out var texture) ? texture : null;
    }

    public Texture2D? IconFor(string blueprintId)
    {
        if (!IconFiles.TryGetValue(blueprintId, out var name))
            return null;
        return Get(name);
    }

    /// <summary>
    /// Returns a white copy of a sheet, used for a short hit-flash overlay.  It
    /// keeps the alpha channel, so only the visible pixels flash.
    /// </summary>
    public Texture2D? GetWhite(string name)
    {
        lock (_whiteTextures)
        {
            if (_whiteTextures.TryGetValue(name, out var cached))
                return cached;
        }

        var image = LoadRaw(RuntimeFolder + name + ".png");
        if (image is null)
            return null;

        for (var y = 0; y < image.GetHeight(); y++)
        {
            for (var x = 0; x < image.GetWidth(); x++)
            {
                var color = image.GetPixel(x, y);
                if (color.A <= 0.01f)
                    continue;
                image.SetPixel(x, y, new Color(1f, 1f, 1f, color.A));
            }
        }

        var flash = ImageTexture.CreateFromImage(image);
        lock (_whiteTextures)
            _whiteTextures[name] = flash;
        return flash;
    }

    public Texture2D? Original(string fileName)
    {
        var key = "original:" + fileName;
        lock (_textures)
        {
            if (_textures.TryGetValue(key, out var cached))
                return cached;
        }

        var image = LoadRaw(OriginalFolder + fileName);
        if (image is null)
            return null;
        var texture = ImageTexture.CreateFromImage(image);
        lock (_textures)
            _textures[key] = texture;
        return texture;
    }

    public void EnsureFont()
    {
        if (_pixelFont is not null)
            return;

        var latinPath = ProjectPath("fonts/fusion-pixel-12px-proportional-sc-latin.woff2");
        var extraPath = ProjectPath("fonts/fusion-pixel-12px-proportional-sc-extra.woff2");
        if (!File.Exists(latinPath) || !File.Exists(extraPath))
        {
            GD.PushWarning("Pixel font files are missing; using the system font.");
            return;
        }

        try
        {
            var latin = LoadFontFile(latinPath);
            var extra = LoadFontFile(extraPath);
            if (latin is null || extra is null)
                return;

            latin.Fallbacks = new Godot.Collections.Array<Font> { extra };
            _pixelFont = latin;
        }
        catch (Exception exception)
        {
            GD.PushWarning("Could not load the pixel font: " + exception.Message);
            _pixelFont = null;
        }
    }

    private FontFile? LoadFontFile(string path)
    {
        var font = new FontFile();
        if (font.LoadDynamicFont(path) != Error.Ok)
        {
            GD.PushWarning($"Godot could not load the font file: {path}");
            return null;
        }
        font.Antialiasing = TextServer.FontAntialiasing.None;
        font.Hinting = TextServer.Hinting.None;
        font.SubpixelPositioning = TextServer.SubpixelPositioning.Disabled;
        return font;
    }

    private void LoadTextures()
    {
        var loaded = 0;
        foreach (var name in RuntimeNames)
        {
            var image = LoadRaw(RuntimeFolder + name + ".png");
            if (image is null)
                continue;
            _textures[name] = ImageTexture.CreateFromImage(image);
            loaded++;
        }

        HasExternalArt = loaded == RuntimeNames.Length;
        var crystal = Original("crystal_core.png");
        HasBoardArt = crystal is not null && CoreBoardNames.All(name => _textures.ContainsKey(name));
    }

    private Image? LoadRaw(string relativePath)
    {
        var path = ProjectPath(relativePath);
        if (!File.Exists(path))
            return null;
        var image = new Image();
        if (image.Load(path) != Error.Ok)
        {
            GD.PushWarning($"Could not load image: {path}");
            return null;
        }
        return image;
    }

    private string ProjectPath(string relativePath) =>
        Path.Combine(_projectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
}
