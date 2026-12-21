using System;

namespace Marigold
{
    internal sealed partial class SchematicOverlay
    {
        private sealed partial class Panel
        {
            private void Display()
            {
                Sandbox.Graphics.GUI.MyGuiControlCheckbox spin = null;
                if (owner.grid == null)
                    Note("Sit in a cockpit to inspect a ship. You can still change display preferences here.");
                Columns(() =>
                {
                    CheckField("Show Marigold HUD", owner.controls.Visible, visible => Run(visible ? "show" : "hide"));

                    Heading("Baseline");
                    string baseline = BaselineName();
                    if (baseline != null)
                        TextRow(T("Damage and repairs are compared with ") + baseline + ".");
                    else
                        Note("No baseline selected. Capture this ship or import a blueprint to get started.");
                    ActionRow("Capture this ship", CaptureBaseline, "Import blueprint", () => Switch(2));
                    Note("Capture and import keep the previous baseline in Saved versions. Click capture again to confirm.");

                    Heading("Rotate the view");
                    spin = CheckField("Rotate automatically", owner.controls.Spin, spinning =>
                    {
                        if (owner.controls.Spin != spinning)
                            Run("spin");
                    });
                    ButtonRow(new[] { "Left", "Right", "Top", "Bottom" },
                        new Action[] { () => SetView("left"), () => SetView("right"), () => SetView("top"), () => SetView("bottom") });
                    ButtonRow(new[] { "Zoom out", "Zoom in", "Reset" },
                        new Action[] { () => Run("out"), () => Run("in"), () => SetView("reset") });
                }, () =>
                {
                    Heading("Fine rotation");
                    ButtonRow(new[] { "Turn left", "Turn right" },
                        new Action[] { () => RotateView(-Math.PI / 12, 0), () => RotateView(Math.PI / 12, 0) });
                    ButtonRow(new[] { "Tilt up", "Tilt down" },
                        new Action[] { () => RotateView(0, -Math.PI / 12), () => RotateView(0, Math.PI / 12) });
                    Note("Fine adjustments pause automatic rotation.");
                    ActionControl("Systems and filters", () => Switch(5));
                    Heading("Inspect");
                    ActionControl("Inspect ship", OpenInspection);
                    Note("Opens a 3D view of your ship that you can turn and zoom. Damaged blocks are tinted and missing blocks are marked.");
                    Heading("Diagnostics");
                    ActionControl("Show damage report", () => Run("report"));
                    ActionControl("Show performance statistics", () => Run("stats"));
                });

                void SetView(string command)
                {
                    Run(command);
                    spin.IsChecked = owner.controls.Spin;
                }

                void RotateView(double yaw, double pitch)
                {
                    owner.controls.RotateView(yaw, pitch);
                    spin.IsChecked = owner.controls.Spin;
                }
            }

            // Damage inspection is parked: it is not shown in the menu for now and returns in a later release.
            // Nothing calls this. The commands and pages behind it (report, filters, inspector, marker pages) still work.
            private void InspectDamageSection()
            {
                Heading("Inspect damage");
                string[] states = DisplayFilter.States.Split(' ');
                var labels = Array.ConvertAll(states, state => state == "all" ? "All states"
                    : state == "faults" ? "Damage and missing" : state == "broken" ? "Non-functional"
                    : System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(state));
                ChoiceField("Block states", labels, Math.Max(0, Array.IndexOf(states, owner.controls.StateFilter)),
                    selected => Run("filter " + states[selected]));
                ActionRow("Show damage report", () => Run("report"), "Systems and filters", () => Switch(5));
                ActionRow("Inspect blocks", OpenInspection);
                Note("Opens the block inspector on its own screen.");
                Heading("Damage marker pages");
                ButtonRow(new[] { "Previous page", "Next page" }, new Action[] { () => Run("page prev"), () => Run("page next") });
            }
        }
    }
}
