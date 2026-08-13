using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Bricscad.ApplicationServices;
using ContinuousBeam.Core.Model;

namespace ContinuousBeam.BricsCAD
{
    /// <summary>
    /// CBPANEL: a "Beam / Support / Loads / Analysis" panel in dark card sections, with the same
    /// moss-green accent CadDiagramRenderer uses for a positive diagram ordinate. Hosted inside a
    /// Bricscad.Windows.PaletteSet (see CbPanelHost) so it docks to the drawing window edges like
    /// the native Properties palette, rather than floating as an independent top-level window.
    /// Every button either fills in one of the PendingXxxInsert holders and runs an
    /// [[CommandMethod]] via Document.SendStringToExecute (see PendingInsertRequests.cs for why),
    /// or - for Run Analysis - runs CBEAMCALC exactly as if typed at the command line.
    /// </summary>
    internal sealed class CbPanelControl : UserControl
    {
        private const string LogoPath = @"C:\00 Work\04 Lisp\Continous Beam\Logo.png";
        private const string CustomSectionLabel = "Custom…";

        private ComboBox sectionCombo = null!;
        private TextBox nameBox = null!;
        private TextBox areaBox = null!;
        private TextBox modulusBox = null!;
        private TextBox inertiaBox = null!;
        private TextBox eiBox = null!;
        private TextBox sectionModulusBox = null!;
        private TextBox shearModulusBox = null!;
        private TextBox beamLengthBox = null!;

        private TextBox udlQBox = null!;
        private TextBox udlLengthBox = null!;
        private TextBox triQMaxBox = null!;
        private TextBox triLengthBox = null!;
        private ComboBox triOrientationCombo = null!;
        private TextBox pointValueBox = null!;

        public CbPanelControl()
        {
            Dock = DockStyle.Fill;
            BackColor = PanelTheme.WindowBackground;
            ForeColor = PanelTheme.PrimaryText;
            Font = new Font("Segoe UI", 9f);
            MinimumSize = new Size(420, 480);

            Controls.Add(BuildBody());
            Controls.Add(BuildHeader());
        }

        private Control BuildHeader()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = PanelTheme.WindowBackground };

            var logoBox = new PictureBox
            {
                Size = new Size(64, 64),
                Location = new Point(20, 20),
                SizeMode = PictureBoxSizeMode.Zoom,
            };
            try { logoBox.Image = Image.FromFile(LogoPath); }
            catch { /* logo is cosmetic only */ }

            var title = new Label
            {
                Text = "Continuous Beam",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = PanelTheme.PrimaryText,
                AutoSize = true,
                Location = new Point(96, 20),
            };
            var subtitle = new Label
            {
                Text = "Beam · Supports · Loads · Analysis",
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = PanelTheme.SecondaryText,
                AutoSize = true,
                // Placed below the title by its own measured height rather than a fixed pixel
                // offset: a hardcoded 28px gap was shorter than the 15pt title's actual line
                // height, so the subtitle's top clipped into the title's descenders.
                Location = new Point(96, title.Location.Y + title.PreferredSize.Height + 4),
            };

            header.Controls.Add(logoBox);
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            header.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = PanelTheme.CardBorder });
            return header;
        }

        private Control BuildBody()
        {
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = PanelTheme.WindowBackground,
                Padding = new Padding(16, 12, 16, 24),
            };

            TableLayoutPanel stack = NewGrid();
            AddStackRow(stack, BuildDefineBeamCard());
            AddStackRow(stack, BuildSupportCard());
            AddStackRow(stack, BuildLoadsCard());
            AddStackRow(stack, BuildRunAnalysisCard());

            body.Controls.Add(stack);
            return body;
        }

        // ----- 1. Define Beam / Choose Beam --------------------------------------------------

        private CardPanel BuildDefineBeamCard()
        {
            CardPanel card = NewCard(out TableLayoutPanel grid);
            AddRow(grid, CardTitle("1  Define Beam"));

            AddRow(grid, FieldLabel("Beam section"));
            sectionCombo = FieldComboBox();
            sectionCombo.Items.Add(CustomSectionLabel);
            foreach (BeamSectionPreset preset in BeamPresetLibrary.All) sectionCombo.Items.Add(preset);
            sectionCombo.SelectedIndexChanged += OnSectionChanged;
            AddRow(grid, sectionCombo);

            AddRow(grid, FieldLabel("Name (editable when Custom)"));
            nameBox = FieldTextBox("Custom");
            AddRow(grid, nameBox);

            AddRow(grid, FieldLabel("Area A (cm²)"));
            areaBox = FieldTextBox();
            AddRow(grid, areaBox);

            AddRow(grid, FieldLabel("Modulus E (N/mm²)"));
            modulusBox = FieldTextBox();
            AddRow(grid, modulusBox);

            AddRow(grid, FieldLabel("Inertia I (cm⁴)"));
            inertiaBox = FieldTextBox();
            AddRow(grid, inertiaBox);

            AddRow(grid, FieldLabel("Rigidity EI (×10⁹ N·mm²) — optional, overrides E & I when set"));
            eiBox = FieldTextBox();
            AddRow(grid, eiBox);

            AddRow(grid, FieldLabel("Section modulus W (cm³)"));
            sectionModulusBox = FieldTextBox();
            AddRow(grid, sectionModulusBox);

            AddRow(grid, FieldLabel("Shear modulus G (N/mm²) — optional, for a future shear-deformation (Timoshenko) upgrade; not used by the current calculation"));
            shearModulusBox = FieldTextBox();
            AddRow(grid, shearModulusBox);

            AddRow(grid, FieldLabel("Beam length (mm)"));
            beamLengthBox = FieldTextBox("6000");
            AddRow(grid, beamLengthBox);

            var insertButton = NewPrimaryButton("Insert Beam");
            insertButton.Click += OnInsertBeamClick;
            AddRow(grid, insertButton);

            int presetIndex = FindPresetIndex("GT24 SINGLE");
            sectionCombo.SelectedIndex = presetIndex >= 0 ? presetIndex : 0;
            return card;
        }

        private int FindPresetIndex(string name)
        {
            for (int i = 0; i < sectionCombo.Items.Count; i++)
                if (sectionCombo.Items[i] is BeamSectionPreset preset && preset.Name == name) return i;
            return -1;
        }

        private void OnSectionChanged(object? sender, EventArgs e)
        {
            if (sectionCombo.SelectedItem is BeamSectionPreset preset)
            {
                nameBox.Text = preset.Name;
                nameBox.Enabled = false;
                areaBox.Text = FormatNumber(preset.AreaCm2);
                sectionModulusBox.Text = FormatNumber(preset.SectionModulusCm3);
                if (preset.EiNmm2.HasValue)
                {
                    eiBox.Text = FormatNumber(preset.EiNmm2.Value / 1_000_000_000.0);
                    modulusBox.Text = string.Empty;
                    inertiaBox.Text = string.Empty;
                }
                else
                {
                    eiBox.Text = string.Empty;
                    modulusBox.Text = FormatNumber(preset.ModulusNmm2);
                    inertiaBox.Text = FormatNumber(preset.InertiaCm4);
                }
            }
            else
            {
                nameBox.Text = "Custom";
                nameBox.Enabled = true;
                areaBox.Text = string.Empty;
                eiBox.Text = string.Empty;
                modulusBox.Text = string.Empty;
                inertiaBox.Text = string.Empty;
                sectionModulusBox.Text = string.Empty;
            }
        }

        private void OnInsertBeamClick(object? sender, EventArgs e)
        {
            if (!TryParsePositive(areaBox.Text, "Area A", out double area)) return;

            bool hasEi = !string.IsNullOrWhiteSpace(eiBox.Text);
            double modulus = 0.0, inertia = 0.0;
            double? eiNmm2 = null;
            if (hasEi)
            {
                if (!TryParsePositive(eiBox.Text, "Rigidity EI", out double eiTimesE9)) return;
                eiNmm2 = eiTimesE9 * 1_000_000_000.0;
            }
            else
            {
                if (!TryParsePositive(modulusBox.Text, "Modulus E", out modulus)) return;
                if (!TryParsePositive(inertiaBox.Text, "Inertia I", out inertia)) return;
            }

            if (!TryParsePositive(sectionModulusBox.Text, "Section modulus W", out double sectionModulus)) return;
            if (!TryParsePositive(beamLengthBox.Text, "Beam length", out double length)) return;

            double? shearModulus = null;
            if (!string.IsNullOrWhiteSpace(shearModulusBox.Text))
            {
                if (!TryParsePositive(shearModulusBox.Text, "Shear modulus G", out double g)) return;
                shearModulus = g;
            }

            PendingBeamInsert.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Custom" : nameBox.Text.Trim();
            PendingBeamInsert.AreaCm2 = area;
            PendingBeamInsert.ModulusNmm2 = modulus;
            PendingBeamInsert.InertiaCm4 = inertia;
            PendingBeamInsert.EiNmm2 = eiNmm2;
            PendingBeamInsert.SectionModulusCm3 = sectionModulus;
            PendingBeamInsert.LengthMm = length;
            PendingBeamInsert.ShearModulusGNmm2 = shearModulus;
            RunCommand("CBINSERTBEAM");
        }

        // ----- 2. Add Support ------------------------------------------------------------------

        private CardPanel BuildSupportCard()
        {
            CardPanel card = NewCard(out TableLayoutPanel grid);
            AddRow(grid, CardTitle("2  Add Support"));
            AddRow(grid, FieldLabel("Click a button, then pick the support location in the drawing."));

            var pinned = NewSecondaryButton("Pinned Support (RPB_10)");
            pinned.Margin = new Padding(0, 10, 0, 8);
            pinned.Click += (s, e) => { PendingSupportInsert.BlockName = "RPB_10"; RunCommand("CBINSERTSUPPORT"); };
            AddRow(grid, pinned);

            var fixedSupport = NewSecondaryButton("Fixed Support");
            fixedSupport.Click += (s, e) => { PendingSupportInsert.BlockName = "Fixed Support"; RunCommand("CBINSERTSUPPORT"); };
            AddRow(grid, fixedSupport);

            return card;
        }

        // ----- 3. Add Loads ---------------------------------------------------------------------

        private CardPanel BuildLoadsCard()
        {
            CardPanel card = NewCard(out TableLayoutPanel grid);
            AddRow(grid, CardTitle("3  Add Loads"));

            AddRow(grid, SectionHeader("Uniform Load  ·  DistributedLoad"));
            AddRow(grid, FieldLabel("Q (kN/m)"));
            udlQBox = FieldTextBox("10");
            AddRow(grid, udlQBox);
            AddRow(grid, FieldLabel("Length (mm)"));
            udlLengthBox = FieldTextBox("3000");
            AddRow(grid, udlLengthBox);
            var udlButton = NewPrimaryButton("Insert UDL");
            udlButton.Click += OnInsertUdlClick;
            AddRow(grid, udlButton);

            AddRow(grid, Divider());

            AddRow(grid, SectionHeader("Triangular Load"));
            AddRow(grid, FieldLabel("Q max (kN/m)"));
            triQMaxBox = FieldTextBox("10");
            AddRow(grid, triQMaxBox);
            AddRow(grid, FieldLabel("Length (mm)"));
            triLengthBox = FieldTextBox("3000");
            AddRow(grid, triLengthBox);
            AddRow(grid, FieldLabel("Orientation"));
            triOrientationCombo = FieldComboBox();
            triOrientationCombo.Items.Add("Decreasing (Q max at insertion point)");
            triOrientationCombo.Items.Add("Increasing (Q max at far end)");
            triOrientationCombo.SelectedIndex = 0;
            AddRow(grid, triOrientationCombo);
            var triButton = NewPrimaryButton("Insert Triangular Load");
            triButton.Click += OnInsertTriangularClick;
            AddRow(grid, triButton);

            AddRow(grid, Divider());

            AddRow(grid, SectionHeader("Point Load  ·  SF_D2"));
            AddRow(grid, FieldLabel("Value (kN)"));
            pointValueBox = FieldTextBox("10");
            AddRow(grid, pointValueBox);
            var pointButton = NewPrimaryButton("Insert Point Load");
            pointButton.Click += OnInsertPointClick;
            AddRow(grid, pointButton);

            return card;
        }

        private void OnInsertUdlClick(object? sender, EventArgs e)
        {
            if (!TryParseNumber(udlQBox.Text, "Q", out double q)) return;
            if (!TryParseNonZero(udlLengthBox.Text, "Length", out double length)) return;
            PendingLoadInsert.Kind = LoadKind.DistributedLoad;
            PendingLoadInsert.Value = q;
            PendingLoadInsert.LengthMm = length;
            RunCommand("CBINSERTLOAD");
        }

        private void OnInsertTriangularClick(object? sender, EventArgs e)
        {
            if (!TryParseNumber(triQMaxBox.Text, "Q max", out double q)) return;
            if (!TryParseNonZero(triLengthBox.Text, "Length", out double length)) return;
            PendingLoadInsert.Kind = LoadKind.TriangularLoad;
            PendingLoadInsert.Value = q;
            PendingLoadInsert.LengthMm = length;
            PendingLoadInsert.Increasing = triOrientationCombo.SelectedIndex == 1;
            RunCommand("CBINSERTLOAD");
        }

        private void OnInsertPointClick(object? sender, EventArgs e)
        {
            if (!TryParseNumber(pointValueBox.Text, "Value", out double value)) return;
            PendingLoadInsert.Kind = LoadKind.PointLoad;
            PendingLoadInsert.Value = value;
            PendingLoadInsert.LengthMm = 0.0;
            RunCommand("CBINSERTLOAD");
        }

        // ----- 4. Run Analysis -------------------------------------------------------------------

        private CardPanel BuildRunAnalysisCard()
        {
            CardPanel card = NewCard(out TableLayoutPanel grid);
            AddRow(grid, CardTitle("4  Run Analysis"));
            AddRow(grid, FieldLabel("Runs CBEAMCALC. Select the Dummy, support and load blocks when prompted."));

            var runButton = NewPrimaryButton("Run Analysis");
            runButton.Height = 40;
            runButton.Font = new Font("Segoe UI Semibold", 10.5f);
            runButton.Margin = new Padding(0, 12, 0, 0);
            runButton.Click += (s, e) => RunCommand("CBEAMCALC");
            AddRow(grid, runButton);

            return card;
        }

        // ----- Command bridge --------------------------------------------------------------------

        private static void RunCommand(string commandName)
        {
            Document? document = Bricscad.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (document == null)
            {
                MessageBox.Show("Open a drawing first.", "Continuous Beam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            document.SendStringToExecute(commandName + "\n", true, false, false);
        }

        // ----- Validation --------------------------------------------------------------------------

        private static bool TryParseNumber(string text, string label, out double value)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                MessageBox.Show(label + " must be a number.", "Continuous Beam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private static bool TryParsePositive(string text, string label, out double value)
        {
            if (!TryParseNumber(text, label, out value)) return false;
            if (value <= 0.0)
            {
                MessageBox.Show(label + " must be greater than zero.", "Continuous Beam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private static bool TryParseNonZero(string text, string label, out double value)
        {
            if (!TryParseNumber(text, label, out value)) return false;
            if (value == 0.0)
            {
                MessageBox.Show(label + " must not be zero.", "Continuous Beam", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        private static string FormatNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        // ----- Layout building blocks ----------------------------------------------------------
        // Every "row" is placed by TableLayoutPanel row index rather than by docking order:
        // stacking several sibling controls with Dock=Top is order-sensitive in WinForms (the
        // last one added ends up on top), which is easy to get backwards. A single-column
        // AutoSize TableLayoutPanel has no such ambiguity - row 0 is always first.

        private static CardPanel NewCard(out TableLayoutPanel grid)
        {
            var card = new CardPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            grid = NewGrid();
            grid.BackColor = PanelTheme.CardBackground;
            card.Controls.Add(grid);
            return card;
        }

        private static TableLayoutPanel NewGrid()
        {
            var grid = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = PanelTheme.WindowBackground,
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            return grid;
        }

        private static void AddRow(TableLayoutPanel grid, Control control)
        {
            grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(control, 0, grid.RowCount - 1);
        }

        private static void AddStackRow(TableLayoutPanel stack, CardPanel card)
        {
            card.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            card.Margin = new Padding(0, 0, 0, 16);
            AddRow(stack, card);
        }

        private static Label CardTitle(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = PanelTheme.PrimaryText,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI Semibold", 12f),
            Margin = new Padding(0, 0, 0, 10),
        };

        private static Label SectionHeader(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = PanelTheme.PrimaryText,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Margin = new Padding(0, 2, 0, 6),
        };

        private static Label FieldLabel(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = PanelTheme.SecondaryText,
            BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(0, 8, 0, 3),
            MaximumSize = new Size(380, 0),
        };

        private static TextBox FieldTextBox(string text = "") => new TextBox
        {
            Text = text,
            Font = new Font("Segoe UI", 9.5f),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = PanelTheme.FieldBackground,
            ForeColor = PanelTheme.PrimaryText,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 2),
        };

        private static ComboBox FieldComboBox() => new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9.5f),
            FlatStyle = FlatStyle.Flat,
            BackColor = PanelTheme.FieldBackground,
            ForeColor = PanelTheme.PrimaryText,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 2),
        };

        private static PillButton NewPrimaryButton(string text) => new PillButton
        {
            Text = text,
            Primary = true,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 10, 0, 0),
        };

        private static PillButton NewSecondaryButton(string text) => new PillButton
        {
            Text = text,
            Primary = false,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 0),
        };

        private static Panel Divider() => new Panel
        {
            Height = 1,
            BackColor = PanelTheme.CardBorder,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 14, 0, 8),
        };
    }
}
