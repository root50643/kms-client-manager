using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KmsClientManager
{
    public sealed class MainForm : Form
    {
        private readonly LicenseInventoryReader inventoryReader;
        private readonly Label windowsNameValue;
        private readonly Label windowsVersionValue;
        private readonly Label windowsRouteValue;
        private readonly Label officeRouteValue;
        private readonly DataGridView windowsGrid;
        private readonly DataGridView officeGrid;
        private readonly DataGridView subscriptionGrid;
        private readonly TextBox hostTextBox;
        private readonly NumericUpDown portInput;
        private readonly CheckBox windowsTargetCheckBox;
        private readonly CheckBox officeTargetCheckBox;
        private readonly Label windowsEligibilityLabel;
        private readonly Label officeEligibilityLabel;
        private readonly Button setActivateButton;
        private readonly Button activateButton;
        private readonly Button restoreButton;
        private readonly Button refreshButton;
        private readonly Label statusLabel;
        private CancellationTokenSource refreshCancellation;
        private InventorySnapshot snapshot;
        private bool isRefreshing;
        private bool isOperating;

        public MainForm()
        {
            inventoryReader = new LicenseInventoryReader();

            Text = "KMS Client Manager";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(900, 680);
            ClientSize = new Size(1040, 760);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 1,
                RowCount = 4
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            GroupBox systemGroup = new GroupBox
            {
                Text = "System and KMS routing",
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(10)
            };
            TableLayoutPanel systemTable = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 4,
                RowCount = 2
            };
            systemTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            systemTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            systemTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            systemTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            systemGroup.Controls.Add(systemTable);

            windowsNameValue = CreateValueLabel();
            windowsVersionValue = CreateValueLabel();
            windowsRouteValue = CreateValueLabel();
            officeRouteValue = CreateValueLabel();
            AddField(systemTable, 0, 0, "Windows:", windowsNameValue);
            AddField(systemTable, 2, 0, "Version:", windowsVersionValue);
            AddField(systemTable, 0, 1, "Windows KMS:", windowsRouteValue);
            AddField(systemTable, 2, 1, "Office KMS:", officeRouteValue);
            root.Controls.Add(systemGroup, 0, 0);

            TabControl tabs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 10) };
            TabPage windowsPage = new TabPage("Windows licensing");
            TabPage officePage = new TabPage("Office and Microsoft 365");
            tabs.TabPages.Add(windowsPage);
            tabs.TabPages.Add(officePage);

            windowsGrid = CreateLicenseGrid();
            windowsPage.Controls.Add(windowsGrid);

            SplitContainer officeSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 205,
                FixedPanel = FixedPanel.None
            };
            officeGrid = CreateLicenseGrid();
            subscriptionGrid = CreateSubscriptionGrid();
            officeSplit.Panel1.Controls.Add(CreateGridPanel("Office, Project, and Visio", officeGrid));
            officeSplit.Panel2.Controls.Add(CreateGridPanel("Microsoft 365 subscription licensing (read-only)", subscriptionGrid));
            officePage.Controls.Add(officeSplit);
            root.Controls.Add(tabs, 0, 1);

            GroupBox settingsGroup = new GroupBox
            {
                Text = "KMS client settings",
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(10)
            };
            TableLayoutPanel settingsTable = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 6,
                RowCount = 4
            };
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            settingsGroup.Controls.Add(settingsTable);

            Label hostLabel = CreateFieldLabel("KMS host:");
            hostTextBox = new TextBox { Dock = DockStyle.Fill, MaxLength = 253, Margin = new Padding(4, 3, 10, 3) };
            Label portLabel = CreateFieldLabel("Port:");
            portInput = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 65535,
                Value = 1688,
                Width = 78,
                TextAlign = HorizontalAlignment.Right,
                Margin = new Padding(4, 3, 12, 3)
            };
            windowsTargetCheckBox = new CheckBox { Text = "Windows", AutoSize = true, Enabled = false, Margin = new Padding(4, 5, 12, 3) };
            officeTargetCheckBox = new CheckBox { Text = "Office", AutoSize = true, Enabled = false, Margin = new Padding(4, 5, 4, 3) };
            windowsTargetCheckBox.CheckedChanged += delegate { UpdateActionAvailability(); };
            officeTargetCheckBox.CheckedChanged += delegate { UpdateActionAvailability(); };

            settingsTable.Controls.Add(hostLabel, 0, 0);
            settingsTable.Controls.Add(hostTextBox, 1, 0);
            settingsTable.Controls.Add(portLabel, 2, 0);
            settingsTable.Controls.Add(portInput, 3, 0);
            settingsTable.Controls.Add(windowsTargetCheckBox, 4, 0);
            settingsTable.Controls.Add(officeTargetCheckBox, 5, 0);

            Label targetSelectionNotice = CreateSecondaryLabel();
            targetSelectionNotice.Text = "Select only targets explicitly authorized by your organization. Eligible targets are not selected automatically.";
            targetSelectionNotice.ForeColor = Color.DarkRed;
            settingsTable.Controls.Add(targetSelectionNotice, 0, 1);
            settingsTable.SetColumnSpan(targetSelectionNotice, 6);

            windowsEligibilityLabel = CreateSecondaryLabel();
            officeEligibilityLabel = CreateSecondaryLabel();
            settingsTable.Controls.Add(windowsEligibilityLabel, 0, 2);
            settingsTable.SetColumnSpan(windowsEligibilityLabel, 3);
            settingsTable.Controls.Add(officeEligibilityLabel, 3, 2);
            settingsTable.SetColumnSpan(officeEligibilityLabel, 3);

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 6, 0, 0)
            };
            setActivateButton = CreateActionButton("Set and Activate", 130);
            activateButton = CreateActionButton("Activate Now", 110);
            restoreButton = CreateActionButton("Restore DNS Discovery", 165);
            refreshButton = CreateActionButton("Refresh", 90);
            setActivateButton.Click += async delegate { await RunElevatedOperationAsync(ElevatedAction.SetActivate); };
            activateButton.Click += async delegate { await RunElevatedOperationAsync(ElevatedAction.Activate); };
            restoreButton.Click += async delegate { await RunElevatedOperationAsync(ElevatedAction.Restore); };
            refreshButton.Click += async delegate { await RefreshInventoryAsync(); };
            buttons.Controls.Add(setActivateButton);
            buttons.Controls.Add(activateButton);
            buttons.Controls.Add(restoreButton);
            buttons.Controls.Add(refreshButton);
            settingsTable.Controls.Add(buttons, 0, 3);
            settingsTable.SetColumnSpan(buttons, 6);
            root.Controls.Add(settingsGroup, 0, 2);

            statusLabel = new Label
            {
                Text = "Ready to inspect licensing status.",
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(2, 8, 2, 0),
                ForeColor = SystemColors.GrayText
            };
            root.Controls.Add(statusLabel, 0, 3);

            Shown += async delegate { await RefreshInventoryAsync(); };
            FormClosed += delegate
            {
                if (refreshCancellation != null)
                {
                    refreshCancellation.Cancel();
                    refreshCancellation.Dispose();
                }
            };

            UpdateActionAvailability();
        }

        private async Task RefreshInventoryAsync()
        {
            if (isRefreshing || isOperating)
            {
                return;
            }

            InventorySnapshot previousSnapshot = snapshot;
            ProductTarget previousSelection = SelectedTargets();
            isRefreshing = true;
            refreshCancellation = new CancellationTokenSource();
            statusLabel.Text = "Reading licensing status...";
            UpdateActionAvailability();

            try
            {
                InventorySnapshot current = await inventoryReader.ReadAsync(refreshCancellation.Token);
                if (IsDisposed)
                {
                    return;
                }

                ProductTarget retainedSelection = TargetSelectionPolicy.Retain(
                    previousSelection,
                    previousSnapshot,
                    current);
                snapshot = current;
                DisplaySnapshot(current, retainedSelection);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    statusLabel.Text = "The status refresh was cancelled.";
                }
            }
            catch (Exception)
            {
                if (!IsDisposed)
                {
                    snapshot = null;
                    ClearSnapshot("Unable to read reliably.");
                    statusLabel.Text = "INVENTORY_UNEXPECTED: Licensing status could not be read reliably.";
                }
            }
            finally
            {
                if (refreshCancellation != null)
                {
                    refreshCancellation.Dispose();
                    refreshCancellation = null;
                }

                isRefreshing = false;
                if (!IsDisposed)
                {
                    UpdateActionAvailability();
                }
            }
        }

        private void DisplaySnapshot(InventorySnapshot current, ProductTarget retainedSelection)
        {
            WindowsSystemInfo windows = current.Windows;
            windowsNameValue.Text = windows.IsReadReliable ? EmptyFallback(windows.Caption) : "Unable to read reliably";
            windowsVersionValue.Text = windows.IsReadReliable
                ? string.Format(CultureInfo.InvariantCulture, "{0} (build {1})", EmptyFallback(windows.Version), EmptyFallback(windows.BuildNumber))
                : "Unable to read reliably";
            windowsRouteValue.Text = FormatRoute(current.WindowsRoute);
            officeRouteValue.Text = InventoryPresentation.FormatOfficeRoute(current);

            windowsGrid.Rows.Clear();
            foreach (ProductLicenseRecord product in current.WindowsProducts)
            {
                windowsGrid.Rows.Add(
                    EmptyFallback(product.Name),
                    FormatChannel(product.Channel),
                    FormatState(product.State),
                    FormatGrace(product.GracePeriodMinutes),
                    EmptyFallback(product.Warning));
            }
            AddEmptyRowIfNeeded(windowsGrid, InventoryPresentation.GetWindowsEmptyMessage(current));

            officeGrid.Rows.Clear();
            foreach (ProductLicenseRecord product in current.OfficeProducts)
            {
                officeGrid.Rows.Add(
                    EmptyFallback(product.Name),
                    FormatChannel(product.Channel),
                    FormatState(product.State),
                    FormatGrace(product.GracePeriodMinutes),
                    EmptyFallback(product.Warning));
            }
            AddEmptyRowIfNeeded(officeGrid, InventoryPresentation.GetOfficeEmptyMessage(current));

            subscriptionGrid.Rows.Clear();
            foreach (Microsoft365LicenseRecord product in current.Microsoft365Products)
            {
                subscriptionGrid.Rows.Add(
                    EmptyFallback(product.Product),
                    EmptyFallback(product.LicenseType),
                    EmptyFallback(product.State));
            }
            if (subscriptionGrid.Rows.Count == 0)
            {
                subscriptionGrid.Rows.Add(
                    InventoryPresentation.GetMicrosoft365EmptyMessage(current),
                    string.Empty,
                    string.Empty);
            }

            bool windowsEligible = current.WindowsEligibility.IsEligible;
            bool officeEligible = current.OfficeEligibility.IsEligible;
            windowsTargetCheckBox.Checked = windowsEligible
                && (retainedSelection & ProductTarget.Windows) == ProductTarget.Windows;
            officeTargetCheckBox.Checked = officeEligible
                && (retainedSelection & ProductTarget.Office) == ProductTarget.Office;
            windowsEligibilityLabel.Text = InventoryPresentation.FormatEligibility("Windows", current.WindowsEligibility);
            officeEligibilityLabel.Text = InventoryPresentation.FormatEligibility("Office", current.OfficeEligibility);
            windowsEligibilityLabel.ForeColor = windowsEligible ? Color.DarkGreen : Color.DarkRed;
            officeEligibilityLabel.ForeColor = officeEligible ? Color.DarkGreen : Color.DarkRed;

            if (current.Errors.Count == 0)
            {
                statusLabel.Text = "Status refreshed and read reliably at " + InventoryPresentation.FormatRefreshTime(DateTime.Now) + ".";
            }
            else
            {
                InventoryError first = current.Errors[0];
                statusLabel.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Refresh completed with {0} issue(s). {1}: {2}",
                    current.Errors.Count,
                    first.Code,
                    first.Message);
            }
        }

        private async Task RunElevatedOperationAsync(ElevatedAction action)
        {
            ProductTarget targets = SelectedTargets();
            if (targets == ProductTarget.None)
            {
                MessageBox.Show(this, "Select at least one eligible target.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ElevatedRequest request;
            if (action == ElevatedAction.SetActivate)
            {
                KmsEndpoint endpoint;
                string validationError;
                if (!EndpointValidator.TryValidate(
                    hostTextBox.Text,
                    portInput.Value.ToString(CultureInfo.InvariantCulture),
                    out endpoint,
                    out validationError))
                {
                    MessageBox.Show(this, validationError, "Invalid KMS endpoint", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    hostTextBox.Focus();
                    return;
                }

                request = ElevatedRequest.CreateSetActivate(targets, endpoint.Host, endpoint.Port);
            }
            else if (action == ElevatedAction.Activate)
            {
                request = ElevatedRequest.CreateActivate(targets);
            }
            else
            {
                request = ElevatedRequest.CreateRestore(targets);
            }

            isOperating = true;
            statusLabel.Text = "Waiting for administrator approval...";
            UpdateActionAvailability();

            try
            {
                ElevationResult result = await ElevationLauncher.RunAsync(request);
                if (IsDisposed || Disposing)
                {
                    return;
                }

                if (result.Cancelled)
                {
                    statusLabel.Text = "The administrator approval request was cancelled. No operation was performed.";
                    return;
                }

                if (!result.Started)
                {
                    statusLabel.Text = "ELEVATION_START_FAILED: " + EmptyFallback(result.Error);
                    return;
                }

                statusLabel.Text = result.ExitCode == 0
                    ? "The operation completed. Refreshing verified status..."
                    : "The operation reported a failure (exit code " + result.ExitCode.ToString(CultureInfo.InvariantCulture) + "). Refreshing verified status...";
            }
            finally
            {
                isOperating = false;
                if (!IsDisposed && !Disposing)
                {
                    UpdateActionAvailability();
                }
            }

            if (IsDisposed || Disposing)
            {
                return;
            }

            await RefreshInventoryAsync();
        }

        private ProductTarget SelectedTargets()
        {
            ProductTarget targets = ProductTarget.None;
            if (windowsTargetCheckBox.Enabled && windowsTargetCheckBox.Checked)
            {
                targets |= ProductTarget.Windows;
            }

            if (officeTargetCheckBox.Enabled && officeTargetCheckBox.Checked)
            {
                targets |= ProductTarget.Office;
            }

            return targets;
        }

        private void UpdateActionAvailability()
        {
            bool canSelect = snapshot != null && !isRefreshing && !isOperating;
            if (snapshot != null)
            {
                windowsTargetCheckBox.Enabled = canSelect && snapshot.WindowsEligibility.IsEligible;
                officeTargetCheckBox.Enabled = canSelect && snapshot.OfficeEligibility.IsEligible;
            }

            bool hasTarget = canSelect && SelectedTargets() != ProductTarget.None;
            setActivateButton.Enabled = hasTarget;
            activateButton.Enabled = hasTarget;
            restoreButton.Enabled = hasTarget;
            hostTextBox.Enabled = canSelect;
            portInput.Enabled = canSelect;
            refreshButton.Enabled = !isRefreshing && !isOperating;
        }

        private void ClearSnapshot(string unavailableText)
        {
            windowsNameValue.Text = unavailableText;
            windowsVersionValue.Text = unavailableText;
            windowsRouteValue.Text = unavailableText;
            officeRouteValue.Text = unavailableText;
            windowsGrid.Rows.Clear();
            officeGrid.Rows.Clear();
            subscriptionGrid.Rows.Clear();
            windowsTargetCheckBox.Checked = false;
            officeTargetCheckBox.Checked = false;
            windowsTargetCheckBox.Enabled = false;
            officeTargetCheckBox.Enabled = false;
            windowsEligibilityLabel.Text = "Windows [WINDOWS_UNKNOWN]: Unable to determine eligibility.";
            officeEligibilityLabel.Text = "Office [OFFICE_UNKNOWN]: Unable to determine eligibility.";
        }

        private static string FormatRoute(KmsRoute route)
        {
            if (route == null)
            {
                return "Unable to read reliably";
            }

            if (route.IsAmbiguous)
            {
                return "Unable to read reliably (ambiguous route)";
            }

            string source;
            switch (route.Source)
            {
                case KmsRouteSource.Configured:
                    source = "configured";
                    break;
                case KmsRouteSource.DnsDiscovered:
                    source = "DNS discovered";
                    break;
                case KmsRouteSource.Registry:
                    source = "registered";
                    break;
                default:
                    source = "DNS discovery";
                    break;
            }

            return route.DisplayText + " (" + source + ")";
        }

        private static string FormatState(LicenseState state)
        {
            switch (state)
            {
                case LicenseState.Licensed:
                    return "Activated";
                case LicenseState.Unlicensed:
                    return "Not activated";
                case LicenseState.InitialGrace:
                    return "Initial grace";
                case LicenseState.AdditionalGrace:
                    return "Additional grace";
                case LicenseState.NonGenuineGrace:
                    return "Non-genuine grace";
                case LicenseState.Notification:
                    return "Notification";
                case LicenseState.ExtendedGrace:
                    return "Extended grace";
                default:
                    return "Unable to read reliably";
            }
        }

        private static string FormatChannel(LicenseChannel channel)
        {
            switch (channel)
            {
                case LicenseChannel.Retail:
                    return "Retail";
                case LicenseChannel.Oem:
                    return "OEM";
                case LicenseChannel.VolumeKmsClient:
                    return "Volume KMS Client";
                case LicenseChannel.VolumeMak:
                    return "Volume MAK";
                case LicenseChannel.VolumeOther:
                    return "Other volume channel";
                case LicenseChannel.Subscription:
                    return "Subscription";
                default:
                    return "Unknown";
            }
        }

        private static string FormatGrace(int? minutes)
        {
            if (!minutes.HasValue)
            {
                return "Not reported";
            }

            TimeSpan duration = TimeSpan.FromMinutes(Math.Max(0, minutes.Value));
            if (duration.TotalDays >= 1)
            {
                return ((int)duration.TotalDays).ToString(CultureInfo.InvariantCulture) + " day(s)";
            }

            return ((int)duration.TotalHours).ToString(CultureInfo.InvariantCulture) + " hour(s)";
        }

        private static string EmptyFallback(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "Not reported" : value;
        }

        private static Label CreateValueLabel()
        {
            return new Label
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                Padding = new Padding(4, 2, 12, 2),
                AutoEllipsis = true
            };
        }

        private static Label CreateFieldLabel(string text)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 5, 0, 3) };
        }

        private static Label CreateSecondaryLabel()
        {
            return new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 5, 12, 0), AutoEllipsis = true };
        }

        private static void AddField(TableLayoutPanel table, int column, int row, string name, Control value)
        {
            table.Controls.Add(CreateFieldLabel(name), column, row);
            table.Controls.Add(value, column + 1, row);
        }

        private static Button CreateActionButton(string text, int width)
        {
            return new Button { Text = text, Width = width, Height = 30, Enabled = false, Margin = new Padding(0, 0, 8, 0) };
        }

        private static DataGridView CreateLicenseGrid()
        {
            DataGridView grid = CreateGrid();
            grid.Columns.Add(CreateTextColumn("Product", 34F));
            grid.Columns.Add(CreateTextColumn("Channel", 18F));
            grid.Columns.Add(CreateTextColumn("Activation status", 16F));
            grid.Columns.Add(CreateTextColumn("Remaining grace", 14F));
            grid.Columns.Add(CreateTextColumn("Notice", 18F));
            return grid;
        }

        private static DataGridView CreateSubscriptionGrid()
        {
            DataGridView grid = CreateGrid();
            grid.Columns.Add(CreateTextColumn("Product", 50F));
            grid.Columns.Add(CreateTextColumn("License type", 25F));
            grid.Columns.Add(CreateTextColumn("Status", 25F));
            return grid;
        }

        private static DataGridView CreateGrid()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.Fixed3D
            };
        }

        private static DataGridViewTextBoxColumn CreateTextColumn(string header, float fillWeight)
        {
            return new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = fillWeight,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
        }

        private static Control CreateGridPanel(string caption, DataGridView grid)
        {
            Panel panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 22, 0, 0) };
            Label label = new Label
            {
                Text = caption,
                Dock = DockStyle.Top,
                Height = 22,
                Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold)
            };
            panel.Controls.Add(grid);
            panel.Controls.Add(label);
            return panel;
        }

        private static void AddEmptyRowIfNeeded(DataGridView grid, string message)
        {
            if (grid.Rows.Count == 0)
            {
                grid.Rows.Add(message, string.Empty, string.Empty, string.Empty, string.Empty);
            }
        }
    }

    internal static class TargetSelectionPolicy
    {
        internal static ProductTarget Retain(
            ProductTarget previousSelection,
            InventorySnapshot previousSnapshot,
            InventorySnapshot currentSnapshot)
        {
            if (previousSnapshot == null || currentSnapshot == null)
            {
                return ProductTarget.None;
            }

            ProductTarget retained = ProductTarget.None;
            if ((previousSelection & ProductTarget.Windows) == ProductTarget.Windows
                && HasSameWindowsIdentity(previousSnapshot, currentSnapshot))
            {
                retained |= ProductTarget.Windows;
            }

            if ((previousSelection & ProductTarget.Office) == ProductTarget.Office
                && HasSameOfficeIdentity(previousSnapshot, currentSnapshot))
            {
                retained |= ProductTarget.Office;
            }

            return retained;
        }

        private static bool HasSameWindowsIdentity(
            InventorySnapshot previousSnapshot,
            InventorySnapshot currentSnapshot)
        {
            Guid previousId;
            Guid currentId;
            return TryGetEligibleWindowsId(previousSnapshot, out previousId)
                && TryGetEligibleWindowsId(currentSnapshot, out currentId)
                && previousId == currentId;
        }

        private static bool TryGetEligibleWindowsId(InventorySnapshot snapshot, out Guid productId)
        {
            productId = Guid.Empty;
            return snapshot.WindowsEligibility != null
                && snapshot.WindowsEligibility.IsEligible
                && Guid.TryParse(snapshot.WindowsEligibility.ProductId, out productId);
        }

        private static bool HasSameOfficeIdentity(
            InventorySnapshot previousSnapshot,
            InventorySnapshot currentSnapshot)
        {
            IList<Guid> previousIds;
            IList<Guid> currentIds;
            if (!TryGetEligibleOfficeIds(previousSnapshot, out previousIds)
                || !TryGetEligibleOfficeIds(currentSnapshot, out currentIds)
                || previousIds.Count != currentIds.Count)
            {
                return false;
            }

            for (int index = 0; index < previousIds.Count; index++)
            {
                if (previousIds[index] != currentIds[index])
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryGetEligibleOfficeIds(
            InventorySnapshot snapshot,
            out IList<Guid> productIds)
        {
            List<Guid> canonicalIds = new List<Guid>();
            productIds = canonicalIds;
            if (snapshot.OfficeEligibility == null || !snapshot.OfficeEligibility.IsEligible)
            {
                return false;
            }

            HashSet<Guid> uniqueIds = new HashSet<Guid>();
            foreach (ProductLicenseRecord product in snapshot.OfficeProducts)
            {
                Guid productId;
                if (product == null
                    || product.Channel != LicenseChannel.VolumeKmsClient
                    || product.State == LicenseState.Unknown
                    || !Guid.TryParse(product.ProductId, out productId)
                    || !uniqueIds.Add(productId))
                {
                    return false;
                }
            }

            if (uniqueIds.Count == 0)
            {
                return false;
            }

            canonicalIds.AddRange(uniqueIds);
            canonicalIds.Sort();
            return true;
        }
    }

    internal static class InventoryPresentation
    {
        internal static string FormatOfficeRoute(InventorySnapshot snapshot)
        {
            if (snapshot == null)
            {
                return "Unable to read reliably";
            }

            bool hasKmsClient = false;
            foreach (ProductLicenseRecord product in snapshot.OfficeProducts)
            {
                if (product != null && product.Channel == LicenseChannel.VolumeKmsClient)
                {
                    hasKmsClient = true;
                    break;
                }
            }

            if (!hasKmsClient)
            {
                return "Not applicable";
            }

            if (!snapshot.OfficeRouteIsAuthoritative)
            {
                return "Unable to read reliably";
            }

            KmsRoute route = snapshot.OfficeRoute;
            if (route == null)
            {
                return "Unable to read reliably";
            }

            if (route.IsAmbiguous)
            {
                return "Unable to read reliably (ambiguous route)";
            }

            string source;
            switch (route.Source)
            {
                case KmsRouteSource.Configured:
                    source = "configured";
                    break;
                case KmsRouteSource.DnsDiscovered:
                    source = "DNS discovered";
                    break;
                default:
                    source = "DNS discovery";
                    break;
            }

            return route.DisplayText + " (" + source + ")";
        }

        internal static string FormatRefreshTime(DateTime value)
        {
            return value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }

        internal static string FormatEligibility(string target, EligibilityInfo eligibility)
        {
            string name = string.IsNullOrWhiteSpace(target) ? "Target" : target;
            if (eligibility == null)
            {
                return name + " [ELIGIBILITY_UNKNOWN]: Unable to determine eligibility.";
            }

            string code = string.IsNullOrWhiteSpace(eligibility.ReasonCode)
                ? "ELIGIBILITY_UNKNOWN"
                : eligibility.ReasonCode;
            string reason = string.IsNullOrWhiteSpace(eligibility.Reason)
                ? "Unable to determine eligibility."
                : eligibility.Reason;
            return name + " [" + code + "]: " + reason;
        }

        internal static string GetWindowsEmptyMessage(InventorySnapshot snapshot)
        {
            return HasErrorPrefix(snapshot, "WINDOWS_LICENSE_")
                ? "Unable to read Windows licensing records reliably."
                : "No Windows licensing records were found.";
        }

        internal static string GetOfficeEmptyMessage(InventorySnapshot snapshot)
        {
            return HasErrorPrefix(snapshot, "OFFICE_LICENSE_") || HasErrorPrefix(snapshot, "OFFICE_PROVIDER_")
                ? "Unable to read Office licensing records reliably."
                : "No Office volume or retail licensing records were found.";
        }

        internal static string GetMicrosoft365EmptyMessage(InventorySnapshot snapshot)
        {
            return HasErrorPrefix(snapshot, "VNEXT_")
                ? "Unable to read Microsoft 365 licensing status reliably."
                : "No Microsoft 365 subscription records were found.";
        }

        private static bool HasErrorPrefix(InventorySnapshot snapshot, string prefix)
        {
            if (snapshot == null || snapshot.Errors == null)
            {
                return true;
            }

            foreach (InventoryError error in snapshot.Errors)
            {
                if (error != null && error.Code.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
