using System;
using Godot;
using HarmonyLib;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

internal static class NestedKeywordTooltip
{

    private static CanvasLayer? _layer;
    private static PanelContainer? _card;
    private static Label? _title;
    private static Label? _subtitle;
    private static Label? _body;
    private static Label? _footer;
    private static RichTextLabel? _activeLabel;

    public static void Apply(Harmony harmony)
    {
        PatchUtil.TryPatch(
            harmony,
            AccessTools.Method(typeof(ItemLinks), nameof(ItemLinks.Bind)),
            typeof(NestedKeywordTooltip),
            postfix: nameof(AfterItemLinksBind));
    }

    private static void AfterItemLinksBind(RichTextLabel label)
    {
        if (!GodotObject.IsInstanceValid(label) || label.HasMeta("clear_choices_hover_bound"))
        {
            return;
        }
        label.SetMeta("clear_choices_hover_bound", true);
        label.MetaHoverStarted += meta => OnMetaHoverStarted(label, meta);
        label.MetaHoverEnded += _ => OnMetaHoverEnded(label);
        label.MetaClicked += _ => Hide();
        label.TreeExiting += () =>
        {
            if (_activeLabel == label)
            {
                Hide();
            }
        };
        label.VisibilityChanged += () =>
        {
            if (_activeLabel == label && !label.IsVisibleInTree())
            {
                Hide();
            }
        };
    }

    private static void OnMetaHoverStarted(RichTextLabel label, Variant meta)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.ShowNestedKeywordTooltips)
        {
            return;
        }
        if (!GodotObject.IsInstanceValid(label) || !label.IsVisibleInTree())
        {
            return;
        }
        string raw = meta.AsString();
        if (string.IsNullOrEmpty(raw) || !raw.StartsWith("item:", StringComparison.Ordinal))
        {
            return;
        }
        string itemId = raw.Substring("item:".Length);
        if (!LiveContext.TryGet(out ScreenContext? ctx, out WorldSnapshot? world, out _) || ctx == null)
        {
            return;
        }

        var preview = ItemPreviewBuilder.Build(ctx.Content, world, itemId, ModConfig.Current.RevealUnknownCodexItems);
        if (preview == null)
        {
            return;
        }

        EnsureBuilt(label);
        if (_card == null || !GodotObject.IsInstanceValid(_card) || _title == null || _subtitle == null || _body == null || _footer == null)
        {
            return;
        }

        _activeLabel = label;
        _title.Text = preview.Title;
        _subtitle.Text = preview.Subtitle;
        _subtitle.Visible = preview.Subtitle.Length > 0;
        _body.Text = TooltipLedger.Plain(TooltipLedger.Parse(preview.Body)?.Lines ?? Array.Empty<TooltipLedger.Line>());
        if (string.IsNullOrWhiteSpace(_body.Text))
        {
            _body.Text = preview.Body;
        }
        _footer.Text = preview.Footer;

        _card.ResetSize();
        _card.Visible = true;
        Callable.From(() => PositionBesideParent(label)).CallDeferred();
    }

    private static void OnMetaHoverEnded(RichTextLabel label)
    {
        if (_activeLabel == label)
        {
            Hide();
        }
    }

    public static void Hide()
    {
        _activeLabel = null;
        if (_card != null && GodotObject.IsInstanceValid(_card))
        {
            _card.Visible = false;
        }
    }

    private static void EnsureBuilt(Node host)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            return;
        }
        Node root = host.GetTree()?.Root ?? host;
        var layer = new CanvasLayer { Name = "ClearChoicesNestedKeywordLayer", Layer = 150 };
        root.AddChild(layer);

        var theme = new Theme { DefaultFontSize = UiType.Size(UiType.Tier.Body) };
        if (UiFonts.Body != null)
        {
            theme.DefaultFont = UiFonts.Body;
        }

        var card = new PanelContainer
        {
            Visible = false,
            Theme = theme,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(360f, 0f)
        };
        card.AddThemeStyleboxOverride("panel", InkSkin.SharedPanel());
        layer.AddChild(card);

        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pad.AddThemeConstantOverride("margin_left", 20);
        pad.AddThemeConstantOverride("margin_right", 20);
        pad.AddThemeConstantOverride("margin_top", 16);
        pad.AddThemeConstantOverride("margin_bottom", 16);
        card.AddChild(pad);

        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddThemeConstantOverride("separation", 6);
        pad.AddChild(col);

        _title = MakeLabel("", UiType.Tier.Action, InkSkin.Rooms.Gold);
        _subtitle = MakeLabel("", UiType.Tier.Caption, InkSkin.Rooms.Muted);
        _body = MakeLabel("", UiType.Tier.Caption, InkSkin.CorePaper);
        _body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _body.CustomMinimumSize = new Vector2(340f, 0f);
        _footer = MakeLabel("", UiType.Tier.Micro, InkSkin.Rooms.Muted);

        col.AddChild(_title);
        col.AddChild(_subtitle);
        var sep = new HSeparator { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.AddChild(sep);
        col.AddChild(_body);
        col.AddChild(_footer);

        _layer = layer;
        _card = card;
    }

    private static void PositionBesideParent(RichTextLabel label)
    {
        if (_card == null || !GodotObject.IsInstanceValid(_card) || !_card.Visible || !GodotObject.IsInstanceValid(label))
        {
            return;
        }

        Vector2 vp = label.GetViewportRect().Size;
        Vector2 size = _card.Size;
        if (size.X < 100f) size = new Vector2(380f, Math.Max(140f, size.Y));

        ItemTooltip? parentTip = FindParentTooltip(label);
        Vector2 pos;
        if (parentTip != null && GodotObject.IsInstanceValid(parentTip))
        {
            Rect2 rect = parentTip.GetGlobalRect();
            float rightX = rect.End.X + 12f;
            float leftX = rect.Position.X - size.X - 12f;
            float x = (rightX + size.X <= vp.X - 12f) ? rightX : Math.Max(12f, leftX);
            float y = Math.Clamp(rect.Position.Y, 12f, Math.Max(12f, vp.Y - size.Y - 12f));
            pos = new Vector2(x, y);
        }
        else
        {
            Vector2 mouse = label.GetGlobalMousePosition();
            float x = (mouse.X + 18f + size.X <= vp.X - 12f) ? (mouse.X + 18f) : Math.Max(12f, mouse.X - size.X - 18f);
            float y = Math.Clamp(mouse.Y + 12f, 12f, Math.Max(12f, vp.Y - size.Y - 12f));
            pos = new Vector2(x, y);
        }

        _card.GlobalPosition = pos;
    }

    private static ItemTooltip? FindParentTooltip(Node node)
    {
        for (Node? cur = node; cur != null; cur = cur.GetParent())
        {
            if (cur is ItemTooltip tip)
            {
                return tip;
            }
        }
        return null;
    }

    private static Label MakeLabel(string text, UiType.Tier tier, Color color)
    {
        var l = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        UiType.Apply(l, tier);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }
}
