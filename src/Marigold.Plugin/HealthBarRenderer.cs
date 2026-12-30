using System;
using Sandbox.Graphics;
using VRageMath;
using VRageRender;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private BarTrails barTrails;

        private static void DrawBand(RectangleF range, Color color, BarPaint paint)
        {
            if (paint.Pips == 0)
            {
                MyRenderProxy.DrawSprite(Texture, ref range, null, color, 0, false, false);
                return;
            }
            for (int i = 0; i < paint.Pips; i++)
            {
                var slice = paint.Slice(range, i);
                if (slice.Width > 0 && slice.Height > 0)
                    MyRenderProxy.DrawSprite(Texture, ref slice, null, color, 0, false, false);
            }
        }

        private void DrawTrail(RectangleF body, HealthBarLayout bar, BarPaint paint, double value,
            int slot, int cells, object members)
        {
            if (bar.Opacity <= 0 || panel != null || healthPreview) return;
            if (barTrails == null) barTrails = new BarTrails(DrawingBars);
            double lost = barTrails.Sample(bar, members, slot, cells, clock.Elapsed.TotalSeconds, value);
            if (lost <= 0) return;
            var ghost = new RectangleF(body.X + (float)(body.Width * value), body.Y, (float)(body.Width * lost), body.Height);
            DrawBand(ghost, new Color(240, 250, 255, (byte)(135 * bar.Opacity)), paint);
        }

        private static void DrawDivider(RectangleF rect, double opacity)
        {
            MyRenderProxy.DrawSprite(Texture, ref rect, null, new Color(12, 22, 32, (byte)(255 * opacity)), 0, false, false);
        }

        private void DrawPortion(RectangleF body, double offset, double fraction, int state, double opacity, BarPaint paint)
        {
            if (fraction <= 0 || opacity <= 0) return;
            uint rgb = DrawingAppearance.HealthBarColor(state);
            var color = new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)(255 * opacity));
            var rect = new RectangleF(body.X + (float)(body.Width * offset), body.Y, (float)(body.Width * fraction), body.Height);
            DrawBand(rect, color, paint);
        }

        private void DrawIntegrity(RectangleF body, IntegrityTotals totals, HealthBarLayout layout,
            BarPaint paint, int slot, int cells, object members = null)
        {
            if (totals.Maximum <= 0) return;
            double opacity = layout.Opacity;
            double offset = 0;
            for (int state = 0; state < 3; state++)
            {
                double fraction = totals.Remaining[state] / totals.Maximum;
                DrawPortion(body, offset, fraction, state, opacity, paint);
                offset += fraction;
            }
            double missing = totals.Missing / totals.Maximum, unknown = totals.Unknown / totals.Maximum;
            DrawPortion(body, 1 - missing - unknown, missing, 3, opacity * .42, paint);
            DrawPortion(body, 1 - unknown, unknown, 4, opacity * .65, paint);
            if (paint.Trail)
                DrawTrail(body, layout, paint, totals.KnownFraction, slot, cells, members);
        }

        private void DrawMember(RectangleF body, MemberHealth member, HealthBarLayout layout,
            BarPaint paint, int slot, BlockSample[] members)
        {
            double opacity = layout.Opacity;
            if (member.State >= 3)
            {
                DrawPortion(body, 0, 1, member.State, opacity * .42, paint);
                DrawPortion(new RectangleF(body.X, body.Y, body.Width, 1), 0, 1, member.State, opacity, paint);
                DrawPortion(new RectangleF(body.X, body.Bottom - 1, body.Width, 1), 0, 1, member.State, opacity, paint);
                if (body.Width > 4)
                {
                    DrawPortion(new RectangleF(body.X, body.Y, 1, body.Height), 0, 1, member.State, opacity, paint);
                    DrawPortion(new RectangleF(body.Right - 1, body.Y, 1, body.Height), 0, 1, member.State, opacity, paint);
                }
            }
            else
                DrawPortion(body, 0, member.Fraction, member.State, opacity, paint);
            if (paint.Trail)
                DrawTrail(body, layout, paint, member.State == 4 ? double.NaN : member.Fraction, slot, members.Length, members);
        }

        private readonly double[] faultUntil = new double[ShipHealth.Names.Length];
        private bool InCombat => combatActivity.FlightView(controls, clock.Elapsed.TotalSeconds, damagePulse.LastHit);

        private bool ShowBar(HealthBarLayout layout, bool fault, bool disabled, double fraction, ref double until, bool unreadable)
        {
            if (layout.Visibility == BarVisibility.Always || hudLayoutPreview != null || healthPreview)
                return true;
            double now = clock.Elapsed.TotalSeconds;
            if (fault) until = now + 5;
            return layout.ShouldShow(fault, disabled, fraction, InCombat, now < until, unreadable);
        }

        private void DrawHealthBars(Vector2 screen)
        {
            if (barTrails != null && !ReferenceEquals(barTrails.Layout, DrawingBars)) barTrails = null;
            for (int group = 0; group < ShipHealth.Names.Length; group++)
            {
                var layout = DrawingBars.Bars[group];
                if (!layout.Enabled)
                    continue;
                bool disabled = health.Counts[group, 2] + health.Counts[group, 3] > 0;
                if (!ShowBar(layout, disabled || health.Counts[group, 1] > 0, disabled,
                    health.Integrity[group].KnownFraction, ref faultUntil[group], health.Integrity[group].Unknown > 0)) continue;
                int segments = layout.Mode == BarMode.Segmented ? health.SegmentCount(group) : 0;
                bool split = segments == 0 && group == 2 && layout.PowerMask != 0;
                int columns = layout.ColumnsFor(segments), rows = layout.RowsFor(segments);
                var bounds = HudLayoutGeometry.Bar(screen, layout, split, rows);
                float width = bounds.Width, height = (float)(layout.Height * screen.Y);
                if (rows > 1) height = bounds.Height - (layout.Label ? HudLayoutGeometry.BarLabelHeight : 0);
                float rowHeight = (height - 2 * (rows - 1)) / rows;
                float x = bounds.X, y = bounds.Y;
                int total = health.Total(group);
                bool integrity = layout.Mode != BarMode.States;
                if (layout.Label)
                {
                    string text = UiText.Get(controls.Language, ShipHealth.Names[group]);
                    if (!layout.TitleOnly)
                        text += (healthPreview ? " [preview]" : "") + ": " + (!health.HasBaseline
                            ? "capture or load a baseline"
                            : total == 0 ? "no baseline blocks" : integrity ? health.Integrity[group].Percent : health.Counts[group, 0] + "/" + total + " healthy blocks");
                    MyGuiManager.DrawString(
                        "White",
                        text,
                        new Vector2(x / screen.X, y / screen.Y),
                        .45f,
                        new Color(255, 255, 255, (byte)(255 * layout.Opacity)),
                        useFullClientArea: true,
                        maxTextWidth: width / screen.X
                    );
                }

                if (layout.Label)
                    y += HudLayoutGeometry.BarLabelHeight;
                var background = new RectangleF(x - 2, y - 2, width + 4, height + 4);
                MyRenderProxy.DrawSprite(Texture, ref background, null, new Color(12, 22, 32, (byte)(210 * layout.Opacity)), 0, false, false);
                if (total == 0)
                    continue;
                var style = BarEffects.Resolve(layout, controls.DefaultBarStyle);
                var body = new RectangleF(x, y, width, height);
                if (segments > 0 && width >= 4 * columns && rowHeight >= 2)
                {
                    bool numbers = layout.SegmentPercent && rowHeight >= 10 && HudLayoutGeometry.SegmentNumbersFit(width, columns);
                    for (int slot = 0; slot < segments; slot++)
                    {
                        var cell = HudLayoutGeometry.SegmentCell(body, slot, columns, rows);
                        var totals = health.Segment(group, slot);
                        DrawIntegrity(cell, totals, layout, new BarPaint(style, cell, segments, numbers), slot, segments);
                        if (numbers && totals.Maximum > 0) DrawSegmentNumber(cell, totals.Percent, layout.Opacity);
                    }
                    continue;
                }
                var paint = new BarPaint(style, body);
                double offset = 0;
                int[, ] sections = split && !integrity ? health.PowerSections(layout.PowerMask) : null;
                for (int section = 0; section < (split ? 4 : 1); section++)
                {
                    float sectionX = x + (float)(width * offset);
                    float sectionWidth;
                    if (integrity)
                    {
                        var totals = health.Integrity[group];
                        if (split)
                        {
                            totals = health.PowerSection(layout.PowerMask, section);
                            if (totals.Maximum == 0) continue;
                        }
                        double fraction = totals.Maximum / health.Integrity[group].Maximum;
                        sectionWidth = width * (float)fraction;
                        DrawIntegrity(new RectangleF(sectionX, y, sectionWidth, height), totals, layout, paint, section, split ? 4 : 1);
                        offset += fraction;
                    }
                    else
                    {
                        double start = offset;
                        for (int state = 0; state < 5; state++)
                        {
                            double portion = (double)(split ? sections[section, state] : health.Counts[group, state]) / total;
                            DrawPortion(body, offset, portion, state, layout.Opacity, paint);
                            offset += portion;
                        }
                        if (offset == start) continue;
                        sectionWidth = width * (float)(offset - start);
                        if (paint.Trail)
                        {
                            int healthy = split ? sections[section, 0] : health.Counts[group, 0];
                            int unknown = split ? sections[section, 4] : health.Counts[group, 4];
                            int size = split ? (int)Math.Round((offset - start) * total) : total;
                            DrawTrail(new RectangleF(sectionX, y, sectionWidth, height), layout, paint,
                                BarEffects.HealthyFraction(healthy, size, unknown), section, split ? 4 : 1, null);
                        }
                    }

                    if (split)
                    {
                        if (sectionX > x)
                        {
                            // Mark power sources by their captions without restarting the pip grid.
                            float mark = paint.Pips > 1 ? Math.Min(3, height) : height;
                            DrawDivider(new RectangleF(sectionX - 1, y + height - mark, 2, mark), layout.Opacity);
                        }

                        if (layout.Label)
                            MyGuiManager.DrawString(
                                "White",
                                UiText.Get(controls.Language, ShipHealth.PowerNames[section]),
                                new Vector2(sectionX / screen.X, (y + height + 2) / screen.Y),
                                .35f,
                                new Color(255, 255, 255, (byte)(255 * layout.Opacity)),
                                useFullClientArea: true,
                                maxTextWidth: sectionWidth / screen.X
                            );
                    }
                }
            }
            DrawCustomHealthBars(screen);
            if (barTrails != null && !barTrails.EndFrame()) barTrails = null;
        }
    }
}
