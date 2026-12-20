using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace ActionEffectRangeReborn.UI;

/// <summary>
/// The building blocks of the plugin's user interface: cards, toggle switches, navigation
/// rows, section headers and the small helpers that keep the settings aligned.
/// </summary>
internal static class Widgets
{
    /// <summary>The measured height of every card, so a card can size itself to its content.</summary>
    private static readonly Dictionary<uint, float> CardHeights = new();

    /// <summary>The average of the measured card heights.</summary>
    private static float Average(IEnumerable<float> values)
    {
        var sum = 0f;
        var count = 0;
        foreach (var v in values)
        {
            sum += v;
            count++;
        }
        return count == 0 ? Theme.Px(96f) : sum / count;
    }

    /// <summary>
    /// A filled, rounded and bordered card that spans the available width and sizes itself to
    /// its content. Dispose the returned scope to close it.
    /// </summary>
    public static CardScope Card(string id, float? padding = null, Vector4? background = null, Vector4? border = null)
        => new(id, Theme.Px(padding ?? Theme.Space.Md), background ?? Theme.Surface, border ?? Theme.Border);

    /// <summary>
    /// A card whose header folds its content away. Draw the content only while
    /// <see cref="CollapsibleScope.Open"/> is true.
    /// </summary>
    public static CollapsibleScope CollapsibleCard(string id, FontAwesomeIcon icon, string title, bool openByDefault = false)
        => new(id, icon, title, openByDefault);

    /// <summary>The font the icon glyphs are drawn with.</summary>
    private static ImFontPtr IconFont => Plugin.PluginInterface.UiBuilder.FontIcon;

    /// <summary>
    /// A pill shaped on/off switch. Returns true on the frame the value changes.
    /// </summary>
    public static bool ToggleSwitch(string id, ref bool value)
    {
        var height = ImGui.GetFrameHeight() * 0.8f;
        var width = height * 1.8f;
        var size = new Vector2(width, height);

        var pos = ImGui.GetCursorScreenPos();
        pos.Y += (ImGui.GetFrameHeight() - height) / 2f;
        ImGui.SetCursorScreenPos(pos);

        var changed = false;
        if (ImGui.InvisibleButton(id, size))
        {
            value = !value;
            changed = true;
        }

        var hovered = ImGui.IsItemHovered();

        // A rounded rectangle cannot take a gradient, so the track is built from two end caps
        // and a gradient between them.
        var off = hovered ? Theme.ButtonActive : Theme.ButtonBg;
        var from = Theme.Lerp(off, Theme.AccentFrom, value ? 1f : 0f);
        var to = Theme.Lerp(off, Theme.AccentTo, value ? 1f : 0f);

        var draw = ImGui.GetWindowDrawList();
        var radius = height / 2f;
        var cy = pos.Y + radius;
        draw.AddCircleFilled(new Vector2(pos.X + radius, cy), radius, Theme.U32(from));
        draw.AddCircleFilled(new Vector2(pos.X + width - radius, cy), radius, Theme.U32(to));
        draw.AddRectFilledMultiColor(
            new Vector2(pos.X + radius, pos.Y),
            new Vector2(pos.X + width - radius, pos.Y + height),
            Theme.U32(from), Theme.U32(to), Theme.U32(to), Theme.U32(from));

        var knobRadius = height / 2f - Theme.Px(2f);
        var knobX = value ? pos.X + width - height / 2f : pos.X + height / 2f;
        draw.AddCircleFilled(new Vector2(knobX, pos.Y + height / 2f), knobRadius,
            Theme.U32(value ? Theme.Ink : Theme.Text));

        return changed;
    }

    /// <summary>
    /// A row in the sidebar navigation: an icon and a label, highlighted when it is the
    /// currently selected page. Returns true on the frame it is clicked.
    /// </summary>
    public static bool NavItem(string id, FontAwesomeIcon icon, string label, bool selected, float width)
    {
        var height = Theme.NavRowHeight;
        var size = new Vector2(width, height);
        var pos = ImGui.GetCursorScreenPos();

        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

        var draw = ImGui.GetWindowDrawList();
        var rounding = Theme.Px(Theme.Radius.Md);
        if (hovered && !selected)
            draw.AddRectFilled(pos, pos + size, Theme.U32(Theme.SurfaceHover), rounding);
        if (selected)
            draw.AddRectFilled(pos, pos + size, Theme.U32(Theme.AccentSoft), rounding);

        var labelColor = selected ? Theme.Accent : hovered ? Theme.Text : Theme.TextMuted;

        // The icon sits in a fixed width slot, so all the labels line up
        var slot = Theme.Px(22f);
        var glyph = icon.ToIconString();
        using (ImRaii.PushFont(IconFont))
        {
            var g = ImGui.CalcTextSize(glyph);
            draw.AddText(
                IconFont,
                ImGui.GetFontSize(),
                pos + new Vector2(Theme.Px(Theme.Space.Md) + (slot - g.X) / 2f, (height - g.Y) / 2f),
                Theme.U32(labelColor), glyph);
        }

        draw.AddText(
            pos + new Vector2(Theme.Px(Theme.Space.Md) + slot + Theme.Px(Theme.Space.Sm), (height - ImGui.GetTextLineHeight()) / 2f),
            Theme.U32(labelColor), label);

        return clicked;
    }

    /// <summary>
    /// A small muted heading for a group of settings, with a hairline running off to the right.
    /// </summary>
    public static void GroupLabel(string text)
    {
        var pos = ImGui.GetCursorScreenPos();
        var size = ImGui.CalcTextSize(text);

        using (ImRaii.PushColor(ImGuiCol.Text, Theme.Accent))
            ImGui.TextUnformatted(text);

        var y = pos.Y + size.Y / 2f;
        var start = pos.X + size.X + Theme.Px(Theme.Space.Sm);
        var end = pos.X + ImGui.GetContentRegionAvail().X;
        if (end > start)
        {
            var line = Theme.U32(Theme.BorderStrong);
            var clear = Theme.U32(Theme.BorderStrong with { W = 0f });
            ImGui.GetWindowDrawList().AddRectFilledMultiColor(
                new Vector2(start, y), new Vector2(end, y + 1f), line, clear, clear, line);
        }

        ImGui.Dummy(new Vector2(0, Theme.Px(2f)));
    }

    /// <summary>A section title inside a card: an accent icon, the title and a hairline beneath.</summary>
    public static void SectionHeader(FontAwesomeIcon icon, string title)
    {
        using (ImRaii.PushFont(IconFont))
        using (ImRaii.PushColor(ImGuiCol.Text, Theme.Accent))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(icon.ToIconString());
        }
        ImGui.SameLine(0, Theme.Px(Theme.Space.Sm));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(title);
        ImGui.Separator();
        ImGui.Spacing();
    }

    /// <summary>
    /// The banner at the top of a page: the page's icon on an accent tile, its name, what the
    /// page is for in muted text beside it, and an accent rule underneath.
    /// </summary>
    public static void PageHeader(FontAwesomeIcon icon, string title, string? intro = null)
    {
        var tile = Theme.TileHeight;
        var rounding = Theme.Px(Theme.Radius.Md);
        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(tile);

        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, Theme.U32(Theme.Sidebar), rounding);
        draw.AddRectFilled(min, max, Theme.U32(Theme.AccentSoft), rounding);
        draw.AddRect(min, max, Theme.U32(Theme.BorderStrong), rounding, ImDrawFlags.None, Theme.Px(1f));

        var glyph = icon.ToIconString();
        using (ImRaii.PushFont(IconFont))
        {
            // AddText scales the glyph, so its measured size has to be scaled by the same
            // factor. Measuring at 100 % but drawing at 140 % puts the icon off centre.
            var fontSize = ImGui.GetFontSize() * 1.4f;
            var g = ImGui.CalcTextSize(glyph) * 1.4f;
            draw.AddText(
                IconFont,
                fontSize,
                (min + max) / 2f - g / 2f,
                Theme.U32(Theme.Accent), glyph);
        }

        ImGui.Dummy(new Vector2(tile));
        ImGui.SameLine(0, Theme.Px(Theme.Space.Md));

        ImGui.BeginGroup();
        {
            ImGui.TextUnformatted(title);
            if (!string.IsNullOrEmpty(intro))
            {
                using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
                    ImGui.TextWrapped(intro);
            }
        }
        ImGui.EndGroup();

        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
        Theme.GradientDivider();
        ImGui.Dummy(new Vector2(0, Theme.Px(Theme.Space.Xs)));
    }

    /// <summary>
    /// A setting row: the label on the left, the control on the right. The label explains the
    /// setting, the control changes it.
    /// </summary>
    public static void Row(string label, string? tooltip, Action control, float controlWidth = 160f)
    {
        if (!TableActive) return;

        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (tooltip != null && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        ImGui.TableNextColumn();

        // The control is aligned to the right edge of the cell, so that it lines up with the
        // switches of the other rows. It is never wider than the cell itself - a control that
        // is too wide would be clipped at the column border by ImGui.
        var width = MathF.Min(Theme.Px(controlWidth), ImGui.GetColumnWidth());
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetColumnWidth() - width));
        ImGui.SetNextItemWidth(width);
        control();
    }

    /// <summary>
    /// A setting row with an on/off switch on the right. The switch is aligned to the right
    /// edge of its column, so all the switches of a card line up.
    /// </summary>
    public static bool ToggleRow(string label, string? tooltip, ref bool value)
    {
        if (!TableActive) return false;

        ImGui.TableNextRow();
        ImGui.TableNextColumn();

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        if (tooltip != null && ImGui.IsItemHovered())
            ImGui.SetTooltip(tooltip);

        ImGui.TableNextColumn();

        // Inside a table cell "GetContentRegionAvail" returns the width of the whole window,
        // not the width of the cell - the column width is the only correct value here.
        var height = ImGui.GetFrameHeight() * 0.8f;
        var width = height * 1.8f;
        var avail = ImGui.GetColumnWidth();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, avail - width));

        return ToggleSwitch("##switch" + label, ref value);
    }

    /// <summary>A row that only shows a label and a read-only value.</summary>
    public static void ValueRow(string label, string value)
    {
        if (!TableActive) return;

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);

        ImGui.TableNextColumn();
        using (ImRaii.PushColor(ImGuiCol.Text, Theme.TextMuted))
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(value);
        }
    }

    /// <summary>
    /// A two column table for the setting rows of a card: a stretched label column and a
    /// fixed width column for the controls. Dispose the returned scope to close it.
    /// </summary>
    /// <remarks>
    /// <c>BeginTable</c> returns <c>false</c> when the table lies outside of the visible area.
    /// In that case there is **no** table in ImGui - calling <c>TableSetupColumn</c> or
    /// <c>TableNextRow</c> would dereference a null pointer and kill the game. The rows are
    /// therefore only drawn when the table is really open.
    /// <br/><br/>
    /// The scope is used with <c>using</c>, so the table and the pushed style variable are
    /// always closed - even if an exception is thrown while the rows are drawn.
    /// </remarks>
    public static SettingsTableScope BeginSettingsTable(string id, float controlWidth = 160f)
        => new(id, controlWidth);

    /// <summary>The table that is currently open, if any.</summary>
    private static SettingsTableScope? _currentTable;

    /// <summary>Whether the settings table that is currently open can take rows.</summary>
    private static bool TableActive => _currentTable?.Active ?? false;

    /// <summary>A settings table that closes itself when it is disposed.</summary>
    internal sealed class SettingsTableScope : IDisposable
    {
        private readonly bool _active;

        public SettingsTableScope(string id, float controlWidth)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, Theme.Px(Theme.Space.Sm, Theme.Space.Xs));

            _active = ImGui.BeginTable(id, 2,
                ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.SizingStretchProp,
                new Vector2(0, 0), 1f);

            if (_active)
            {
                ImGui.TableSetupColumn("##label", ImGuiTableColumnFlags.WidthStretch, 1f);
                ImGui.TableSetupColumn("##control", ImGuiTableColumnFlags.WidthFixed, Theme.Px(controlWidth));
            }

            _currentTable = this;
        }

        /// <summary>Whether the table really exists (it can be completely invisible).</summary>
        public bool Active => _active;

        public void Dispose()
        {
            if (ReferenceEquals(_currentTable, this)) _currentTable = null;

            // "Only call EndTable() if BeginTable() returns true!" - otherwise ImGui would
            // close a table that does not exist.
            if (_active) ImGui.EndTable();

            ImGui.PopStyleVar();
        }
    }

    /// <summary>A card that fills itself to the height of its content.</summary>
    internal sealed class CardScope : IDisposable
    {
        private readonly uint _key;
        private readonly float _pad;
        private readonly bool _drawn;
        private readonly Vector4 _bg;
        private readonly Vector4 _border;
        private readonly Vector2 _min;
        private readonly float _width;
        private float _height;

        public CardScope(string id, float pad, Vector4 bg, Vector4 border)
        {
            _pad = pad;
            _bg = bg;
            _border = border;

            var label = $"###card{id}";
            _key = ImGui.GetID(label);

            // A child window cannot size itself to its content, so it opens at the height it
            // needed last time. The card is drawn behind it at the height just measured.
            if (!CardHeights.TryGetValue(_key, out _height))
                _height = CardHeights.Count > 0 ? Average(CardHeights.Values) : Theme.Px(96f);

            _min = ImGui.GetCursorScreenPos();
            _width = ImGui.GetContentRegionAvail().X;

            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.Border, Vector4.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, Theme.Px(Theme.Radius.Md));
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(pad));

            _drawn = ImGui.BeginChild(label, new Vector2(0, _height), true,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
                ImGuiWindowFlags.AlwaysUseWindowPadding);

            // Controls inside the card keep a visible edge against the card fill.
            ImGui.PushStyleColor(ImGuiCol.Border, Theme.BorderStrong);
        }

        public void Dispose()
        {
            var height = _height;
            if (_drawn)
            {
                // The cursor inside the child starts at the top padding, so the padding is
                // added once more to get the full height of the card. The item spacing is
                // subtracted, because it is only a gap to the next element.
                height = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + _pad;
                if (height < Theme.Px(24f)) height = Theme.Px(24f);
                CardHeights[_key] = height;
            }

            ImGui.PopStyleColor();
            ImGui.EndChild();
            ImGui.PopStyleVar(3);
            ImGui.PopStyleColor(2);

            var max = _min + new Vector2(_width, height);
            var rounding = Theme.Px(Theme.Radius.Md);
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(_min, max, Theme.U32(_bg), rounding);
            draw.AddRect(_min, max, Theme.U32(_border), rounding, ImDrawFlags.None, Theme.Px(1f));

            // What follows is shifted by the difference between the measured and the assumed
            // height, so nothing jumps when a card grows.
            var delta = height - _height;
            if (Math.Abs(delta) > 0.5f)
            {
                ImGui.SetCursorPosY(ImGui.GetCursorPosY() + delta - ImGui.GetStyle().ItemSpacing.Y);
                ImGui.Dummy(Vector2.Zero);
            }
        }
    }

    /// <summary>A card whose contents can be folded away by clicking its header.</summary>
    internal sealed class CollapsibleScope : IDisposable
    {
        private static readonly Dictionary<string, bool> SectionStates = new();

        private readonly CardScope _card;

        /// <summary>Whether the contents of the card are visible.</summary>
        public bool Open { get; }

        public CollapsibleScope(string id, FontAwesomeIcon icon, string title, bool openByDefault)
        {
            _card = new CardScope(id, Theme.Px(Theme.Space.Md), Theme.Surface, Theme.Border);

            // The default applies only until the user chooses a state. Keeping that explicit
            // state also lets a section with openByDefault=true stay collapsed.
            if (!SectionStates.TryGetValue(id, out var open))
                open = openByDefault;

            var pos = ImGui.GetCursorScreenPos();
            var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());

            if (ImGui.InvisibleButton($"###header{id}", size))
            {
                open = !open;
                SectionStates[id] = open;
            }

            var hovered = ImGui.IsItemHovered();
            if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

            var draw = ImGui.GetWindowDrawList();
            var textY = pos.Y + (size.Y - ImGui.GetTextLineHeight()) / 2f;
            var slot = Theme.Px(22f);
            var x = pos.X;

            var iconColor = open ? Theme.Accent : hovered ? Theme.Text : Theme.TextMuted;
            var glyph = icon.ToIconString();
            using (ImRaii.PushFont(IconFont))
            {
                var g = ImGui.CalcTextSize(glyph);
                draw.AddText(
                    IconFont,
                    ImGui.GetFontSize(),
                    new Vector2(x + (slot - g.X) / 2f, pos.Y + (size.Y - g.Y) / 2f),
                    Theme.U32(iconColor), glyph);
            }
            x += slot + Theme.Px(Theme.Space.Sm);

            draw.AddText(new Vector2(x, textY), Theme.U32(open ? Theme.Text : Theme.TextMuted), title);

            var chevron = (open ? FontAwesomeIcon.AngleDown : FontAwesomeIcon.AngleRight).ToIconString();
            using (ImRaii.PushFont(IconFont))
            {
                var g = ImGui.CalcTextSize(chevron);
                draw.AddText(
                    IconFont,
                    ImGui.GetFontSize(),
                    new Vector2(pos.X + size.X - slot + (slot - g.X) / 2f, pos.Y + (size.Y - g.Y) / 2f),
                    Theme.U32(hovered ? Theme.Text : Theme.TextMuted), chevron);
            }

            if (open)
            {
                // The accent gradient under the header, fading out to the right
                var p = ImGui.GetCursorScreenPos();
                var w = ImGui.GetContentRegionAvail().X;
                var from = Theme.U32(Theme.AccentFrom);
                var to = Theme.U32(Theme.AccentTo with { W = 0f });
                draw.AddRectFilledMultiColor(p, p + new Vector2(w, Theme.Px(1.5f)), from, to, to, from);
                ImGui.Dummy(new Vector2(w, Theme.Px(1.5f) + Theme.Px(Theme.Space.Xs)));
            }

            Open = open;
        }

        public void Dispose() => _card.Dispose();
    }
}
