using System;
using Godot;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class ClearChoicesPanel
{
    private static CanvasLayer? _layer;
    private static ColorRect? _backdrop;
    private static PanelContainer? _panel;
    private static VBoxContainer? _body;

    public static bool IsOpen => _layer != null && GodotObject.IsInstanceValid(_layer) && _layer.Visible;

    public static void Hide()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            _layer.Visible = false;
        }
        if (_panel != null && GodotObject.IsInstanceValid(_panel))
        {
            _panel.Visible = false;
        }
    }

    public static void Toggle(GameBootstrap host)
    {
        EnsureBuilt(host);
        if (_layer == null || _panel == null)
        {
            return;
        }
        if (IsOpen)
        {
            Hide();
            return;
        }
        Rebuild();
        _layer.Visible = true;
        _panel.Visible = true;
    }

    private static void EnsureBuilt(GameBootstrap host)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            return;
        }

        var layer = new CanvasLayer { Name = "ClearChoicesLayer", Layer = 142, Visible = false };
        host.AddChild(layer);

        var backdrop = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        backdrop.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed
                && (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right))
            {
                Hide();
                backdrop.GetViewport()?.SetInputAsHandled();
            }
        };
        layer.AddChild(backdrop);

        var theme = new Theme { DefaultFontSize = UiType.Size(UiType.Tier.Body) };
        if (UiFonts.Body != null)
        {
            theme.DefaultFont = UiFonts.Body;
        }

        var panel = new PanelContainer
        {
            Visible = true,
            Theme = theme,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ClipContents = true,
            AnchorLeft = 0.16f,
            AnchorRight = 0.84f,
            AnchorTop = 0.08f,
            AnchorBottom = 0.92f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = 0f,
            OffsetBottom = 0f
        };
        panel.AddThemeStyleboxOverride("panel", InkSkin.SharedPanel());
        backdrop.AddChild(panel);

        var padding = new MarginContainer();
        padding.AddThemeConstantOverride("margin_left", 36);
        padding.AddThemeConstantOverride("margin_top", 24);
        padding.AddThemeConstantOverride("margin_right", 36);
        padding.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(padding);

        var root = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        root.AddThemeConstantOverride("separation", 12);
        padding.AddChild(root);

        var header = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 12);
        root.AddChild(header);

        var title = MakeLabel(
            "明示抉择 · 选项效果预览 / Clear Choices · Outcomes",
            UiType.Tier.Title, InkSkin.Rooms.Gold);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(title);

        var close = new Button
        {
            Text = "×",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(64f, 64f),
            TooltipText = PreviewText.L("关闭 (Esc / 点击空白处)", "Close (Esc / Click outside)")
        };
        UiType.Apply(close, UiType.Tier.Title);
        InkSkin.VenueButton(close);
        close.Pressed += Hide;
        header.AddChild(close);

        root.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        root.AddChild(scroll);

        var body = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        body.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(body);

        root.AddChild(new HSeparator());
        var foot = MakeLabel(
            $"{ClearChoicesMod.HotkeyDisplay}: Toggle panel (config.json). Hover any choice, stat, or keyword for live mechanical details.",
            UiType.Tier.Caption, InkSkin.Rooms.Muted);
        foot.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        root.AddChild(foot);

        _layer = layer;
        _backdrop = backdrop;
        _panel = panel;
        _body = body;
    }

    private static void Rebuild()
    {
        if (_body == null || !GodotObject.IsInstanceValid(_body))
        {
            return;
        }
        foreach (Node child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        var cfg = ModConfig.Current;
        AddToggle("Master Switch / 总开关", cfg.Enabled, v => cfg.Enabled = v);

        AddSection("Choices & Story / 选项与剧情");
        AddToggle("Road, Beast & Door Choices / 奇遇、妖兽与登门选项", cfg.ShowRoadAndEncounters, v => cfg.ShowRoadAndEncounters = v);
        AddToggle("Story & Recollection Dialogues / 主支线与回忆对白", cfg.ShowMainlineDialogues, v => cfg.ShowMainlineDialogues = v);
        AddToggle("Hidden Flags, Chains & Ripples / 隐藏标记、后续与波及圈", cfg.ShowHiddenDetails, v => cfg.ShowHiddenDetails = v);

        AddSection("Progression & UI / 境界与界面");
        AddToggle("Progression & Breakthroughs / 境界根基与突破透视", cfg.ShowProgressionPreviews, v => cfg.ShowProgressionPreviews = v);
        AddToggle("Nested Keyword Previews / 词条悬停预览", cfg.ShowNestedKeywordTooltips, v => cfg.ShowNestedKeywordTooltips = v);

        AddSection("Build, Combat & World / 养成、战斗与世界");
        AddToggle("Build, Gear & Pill Pool / 气运、灵根、装备与药力", cfg.ShowBuildAndGearDetails, v => cfg.ShowBuildAndGearDetails = v);
        AddToggle("Combat & Skills / 战斗对阵与功法机制", cfg.ShowCombatDetails, v => cfg.ShowCombatDetails = v);
        AddToggle("Forge, Refine, Shop & Auction / 炼器、商肆与拍卖", cfg.ShowCraftAndTradeDetails, v => cfg.ShowCraftAndTradeDetails = v);
        AddToggle("World, Arrays, Trials & Social / 赌石、试药、阵法与社交", cfg.ShowSocialAndWorldDetails, v => cfg.ShowSocialAndWorldDetails = v);

        AddSection("Fog Overrides (Opt-in) / 迷雾透视（默认关闭）");
        AddToggle("Reveal Hidden Situations / 透视未识破局势", cfg.RevealHiddenSituations, v => cfg.RevealHiddenSituations = v);
        AddToggle("Show Real Roll Results / 显示真实随机结果", cfg.ShowRealRolls, v => cfg.ShowRealRolls = v);
        AddToggle("Preview Unrecognized Codex Items / 预览未收录图鉴物品", cfg.RevealUnknownCodexItems, v => cfg.RevealUnknownCodexItems = v);
    }

    private static void AddSection(string title)
    {
        var label = MakeLabel(title, UiType.Tier.Caption, InkSkin.Rooms.Muted);
        _body?.AddChild(label);
    }

    private static void AddToggle(string label, bool value, Action<bool> setter)
    {
        var btn = new Button
        {
            Text = $"{label}: {(value ? "ON" : "OFF")}",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 48f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        UiType.Apply(btn, UiType.Tier.Action);
        if (value)
        {
            GameCompat.Golden(btn);
        }
        else
        {
            InkSkin.VenueButton(btn);
        }
        btn.Pressed += () =>
        {
            setter(!value);
            ModConfig.Save();
            Callable.From(Rebuild).CallDeferred();
        };
        _body?.AddChild(btn);
    }

    private static Label MakeLabel(string text, UiType.Tier tier, Color color)
    {
        var label = new Label { Text = text };
        UiType.Apply(label, tier);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
