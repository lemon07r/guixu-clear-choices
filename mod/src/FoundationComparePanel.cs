using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class FoundationComparePanel
{
    private static CanvasLayer? _layer;
    private static ColorRect? _backdrop;
    private static PanelContainer? _panel;
    private static HFlowContainer? _tierBar;
    private static VBoxContainer? _rowsBox;
    private static Label? _foot;
    private static CultivationModelDefinition? _model;
    private static IReadOnlyList<string>? _strokes;
    private static bool _isRootless;
    private static string _selectedTier = "下";

    public static bool IsOpen => _layer != null && GodotObject.IsInstanceValid(_layer) && _layer.Visible;

    public static void Show(
        Node host,
        CultivationModelDefinition model,
        IReadOnlyList<string>? currentStrokes = null,
        bool isRootless = false)
    {
        if (!GodotObject.IsInstanceValid(host))
        {
            return;
        }
        EnsureBuilt(host);
        if (_panel == null || !GodotObject.IsInstanceValid(_panel))
        {
            return;
        }
        _model = model;
        _strokes = currentStrokes;
        _isRootless = isRootless;
        if (string.IsNullOrEmpty(_selectedTier) && model.BreakthroughForm.Tiers.Count > 0)
        {
            _selectedTier = model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore).First().Name;
        }
        Rebuild();
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            _layer.Visible = true;
        }
        _panel.Visible = true;
    }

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

    private static void EnsureBuilt(Node host)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            return;
        }

        Node root = host.GetTree()?.Root ?? host;
        var layer = new CanvasLayer { Name = "ClearChoicesFoundationGuideLayer", Layer = 141, Visible = false };
        root.AddChild(layer);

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
            AnchorLeft = 0.08f,
            AnchorRight = 0.92f,
            AnchorTop = 0.07f,
            AnchorBottom = 0.93f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = 0f,
            OffsetBottom = 0f
        };
        panel.AddThemeStyleboxOverride("panel", InkSkin.SharedPanel());
        backdrop.AddChild(panel);

        var pad = new MarginContainer();
        pad.AddThemeConstantOverride("margin_left", 32);
        pad.AddThemeConstantOverride("margin_right", 32);
        pad.AddThemeConstantOverride("margin_top", 24);
        pad.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(pad);

        var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 12);
        pad.AddChild(vbox);

        var header = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(header);

        var title = MakeLabel(
            PreviewText.L("七大道台 × 四档筑基成色总览", "7 Foundation Platforms × 4 Quality Tiers"),
            UiType.Tier.Title, InkSkin.Rooms.Gold);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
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

        var tierBar = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        tierBar.AddThemeConstantOverride("h_separation", 12);
        tierBar.AddThemeConstantOverride("v_separation", 8);
        vbox.AddChild(tierBar);

        vbox.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        vbox.AddChild(scroll);

        var rowsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        rowsBox.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(rowsBox);

        vbox.AddChild(new HSeparator());
        var foot = MakeLabel("", UiType.Tier.Caption, InkSkin.Rooms.Muted);
        foot.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        vbox.AddChild(foot);

        _layer = layer;
        _backdrop = backdrop;
        _panel = panel;
        _tierBar = tierBar;
        _rowsBox = rowsBox;
        _foot = foot;
    }

    private static void Rebuild()
    {
        if (_model == null || _tierBar == null || _rowsBox == null ||
            !GodotObject.IsInstanceValid(_tierBar) || !GodotObject.IsInstanceValid(_rowsBox))
        {
            return;
        }

        foreach (Node c in _tierBar.GetChildren())
        {
            _tierBar.RemoveChild(c);
            c.QueueFree();
        }
        foreach (Node c in _rowsBox.GetChildren())
        {
            _rowsBox.RemoveChild(c);
            c.QueueFree();
        }

        var tiers = _model.BreakthroughForm.Tiers.OrderBy(t => t.MinScore).ToList();
        BreakthroughFormTier activeTier = tiers.FirstOrDefault(t => t.Name == _selectedTier) ?? tiers.First();
        int gate2 = CombatLoadoutRules.SpiritGateOf(_model, "筑基");
        int gate3 = CombatLoadoutRules.SpiritGateOf(_model, "金丹");
        if (_foot != null)
        {
            _foot.Text = PreviewText.L(
                $"属性说明：杀伐/道法分别加成对应招式｜可控念力 >{gate2} 解锁第2法宝格，>{gate3} 解锁第3格｜遁速影响移速、闪避与撤离｜非复合平票取最后所选。",
                $"Stats: Might/Dao scale Body/Spell moves | Control Capacity >{gate2} unlocks Slot 2, >{gate3} unlocks Slot 3 | Swiftness affects speed, evasion and fleeing | Non-hybrid ties break by most recent mark.");
        }

        var tierHint = MakeLabel(PreviewText.L("筑基成色：", "Form Tier:"), UiType.Tier.Body, InkSkin.Rooms.Gold);
        tierHint.VerticalAlignment = VerticalAlignment.Center;
        _tierBar.AddChild(tierHint);

        foreach (BreakthroughFormTier t in tiers)
        {
            bool active = t.Name == activeTier.Name;
            var btn = new Button
            {
                Text = $"{PreviewText.T(t.Name)} ({PreviewText.L($"属性+{t.RealmSharePct}%", $"+{t.RealmSharePct}%")})",
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(150f, 44f)
            };
            UiType.Apply(btn, UiType.Tier.Action);
            if (active) GameCompat.Golden(btn); else InkSkin.VenueButton(btn);
            string tierName = t.Name;
            btn.Pressed += () =>
            {
                _selectedTier = tierName;
                Callable.From(Rebuild).CallDeferred();
            };
            _tierBar.AddChild(btn);
        }

        _rowsBox.AddChild(MakeLabel(ProgressionPreviewer.FoundationDeltaLabel(_model), UiType.Tier.Caption, InkSkin.Rooms.Muted));
        var rows = ProgressionPreviewer.BuildPlatformComparisonRows(_model, activeTier, _strokes, _isRootless);
        foreach (var row in rows)
        {
            var card = new PanelContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            var sb = new StyleBoxFlat
            {
                BgColor = row.Reachability?.IsCurrentProjected == true
                    ? new Color(0.18f, 0.24f, 0.17f, 0.92f)
                    : new Color(0.10f, 0.13f, 0.11f, 0.85f),
                BorderColor = row.Reachability?.IsCurrentProjected == true
                    ? InkSkin.Rooms.Gold
                    : new Color("323e35"),
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 10,
                CornerRadiusTopRight = 10,
                CornerRadiusBottomLeft = 10,
                CornerRadiusBottomRight = 10,
                ContentMarginLeft = 16,
                ContentMarginRight = 16,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            card.AddThemeStyleboxOverride("panel", sb);

            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 4);
            card.AddChild(col);

            var top = new HBoxContainer();
            top.AddThemeConstantOverride("separation", 12);
            col.AddChild(top);

            string badge = "";
            if (row.Reachability != null)
            {
                if (row.Reachability.IsCurrentProjected)
                {
                    badge = PreviewText.L("【当前预计】", " [PROJECTED]");
                }
                else if (row.Reachability.ReachableIn10)
                {
                    badge = PreviewText.L($"（10层内可达：+{row.Reachability.MinExtraMarks}笔）", $" (≤10: +{row.Reachability.MinExtraMarks})");
                }
                else if (row.Reachability.ReachableIn14)
                {
                    badge = PreviewText.L($"（11~14层可达：+{row.Reachability.MinExtraMarks}笔）", $" (11–14: +{row.Reachability.MinExtraMarks})");
                }
                else
                {
                    badge = PreviewText.L("（当前已不可达）", " (Unreachable)");
                }
            }

            var nameLbl = MakeLabel(
                $"{PreviewText.T(row.Platform.Name)}{badge}",
                UiType.Tier.Body,
                row.Reachability?.IsCurrentProjected == true ? InkSkin.Rooms.Gold : InkSkin.CorePaper);
            nameLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(nameLbl);

            var reqLbl = MakeLabel(
                $"{row.UnlockCondition}  |  {row.SplitSummary}  |  {PreviewText.L("结丹：", "Lean: ")}{row.GoldenLeanSummary}",
                UiType.Tier.Caption, InkSkin.Rooms.Muted);
            top.AddChild(reqLbl);

            var statsLbl = MakeLabel(row.StatGainsSummary, UiType.Tier.Caption, InkSkin.CorePaper);
            statsLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(statsLbl);

            var traitLbl = MakeLabel(
                $"{PreviewText.L("特性：", "Trait: ")}{row.TraitSummary}",
                UiType.Tier.Caption, InkSkin.Rooms.Gold);
            traitLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(traitLbl);

            _rowsBox.AddChild(card);
        }
    }

    private static Label MakeLabel(string text, UiType.Tier tier, Color color)
    {
        var label = new Label { Text = text };
        UiType.Apply(label, tier);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
