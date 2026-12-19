using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace AirportSystem;

// One DataRow for the Avalonia grid: cells bind to [ColumnName].
// (DataRowView has two indexers, which Avalonia bindings cannot choose between.)
public class RowItem
{
    public DataRow Row { get; }

    public RowItem(DataRow row) => Row = row;

    public object? this[string column]
    {
        get => Row.RowState == DataRowState.Detached || Row.IsNull(column) ? null : Row[column];
        // DataRow converts the text to the column type or throws ArgumentException,
        // which the grid shows as an invalid cell.
        set
        {
            try
            {
                Row[column] = value is null || value is string { Length: 0 } ? DBNull.Value : value;
            }
            catch
            {
                Row.CancelEdit(); // a refused period must not stay in the row as a proposed value
                throw;
            }
        }
    }
}

// Column shown as a drop-down list of names from the parent table (like DataGridViewComboBoxColumn).
public record Lookup(string Column, DataTable Parent, string DisplayColumn);

public record LookupItem(object Value, string Name);

// Editable table for one DataTable: grid, Add / Delete buttons and a status line.
public class DataTableEditor : DockPanel
{
    private readonly DataTable table;
    private readonly DataView view;
    private readonly DataGrid grid;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 36 };

    public DataGrid Grid => grid;

    public int RowCount => view.Count;

    // Value for a parent key of a new row; by default the first parent row.
    public Func<DataRelation, object?>? ParentValue { get; set; }

    // Optional check before deleting: returns the reason why the row cannot be deleted, or null.
    public Func<DataRow, string?>? WhyCannotDelete { get; set; }

    public string Status
    {
        get => status.Text ?? "";
        set => status.Text = value;
    }

    public string RowFilter
    {
        get => view.RowFilter ?? "";
        set
        {
            view.RowFilter = value;
            Refresh();
        }
    }

    public DataTableEditor(DataTable table, Lookup[]? lookups = null, params string[] readOnly)
    {
        this.table = table;
        view = new DataView(table);
        grid = new DataGrid
        {
            Name = table.TableName + "Grid",
            AutoGenerateColumns = false, CanUserSortColumns = false, CanUserResizeColumns = true,
            GridLinesVisibility = DataGridGridLinesVisibility.All, SelectionMode = DataGridSelectionMode.Extended,
            HeadersVisibility = DataGridHeadersVisibility.All, MinHeight = 140
        };
        foreach (DataColumn column in table.Columns)
        {
            if (lookups?.FirstOrDefault(l => l.Column == column.ColumnName) is { } lookup)
            {
                grid.Columns.Add(LookupColumn(lookup));
                continue;
            }
            var binding = new Binding($"[{column.ColumnName}]") { Mode = BindingMode.TwoWay };
            if (column.DataType == typeof(DateTime))
                binding.StringFormat = "yyyy-MM-dd";
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = column.ColumnName, Binding = binding,
                IsReadOnly = column.AutoIncrement || readOnly.Contains(column.ColumnName),
                Width = column.DataType == typeof(string)
                    ? new DataGridLength(1, DataGridLengthUnitType.Star)
                    : new DataGridLength(column.AutoIncrement ? 100 : 120)
            });
        }

        var add = new Button { Content = "Add row", Name = table.TableName + "AddButton" };
        add.Click += (_, _) => AddRow();
        var delete = new Button { Content = "Delete selected rows", Name = table.TableName + "DeleteButton" };
        delete.Click += (_, _) => DeleteSelected();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Avalonia.Thickness(0, 12, 0, 8)
        };
        buttons.Children.Add(add);
        buttons.Children.Add(delete);

        SetDock(status, Dock.Bottom);
        SetDock(buttons, Dock.Bottom);
        Children.Add(status);
        Children.Add(buttons);
        Children.Add(grid);
        Refresh();
    }

    private static DataGridTemplateColumn LookupColumn(Lookup lookup)
    {
        string key = lookup.Parent.PrimaryKey[0].ColumnName;
        return new DataGridTemplateColumn
        {
            Header = lookup.Column,
            Width = new DataGridLength(200),
            CellTemplate = new FuncDataTemplate<RowItem>((_, _) =>
            {
                var combo = new ComboBox
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    ItemsSource = lookup.Parent.AsEnumerable()
                        .Where(r => r.RowState != DataRowState.Deleted)
                        .Select(r => new LookupItem(r[key], r[lookup.DisplayColumn]?.ToString() ?? ""))
                        .ToList(),
                    DisplayMemberBinding = new Binding(nameof(LookupItem.Name)),
                    SelectedValueBinding = new Binding(nameof(LookupItem.Value))
                };
                combo.Bind(ComboBox.SelectedValueProperty,
                    new Binding($"[{lookup.Column}]") { Mode = BindingMode.TwoWay });
                return combo;
            })
        };
    }

    // DataView does not raise collection notifications for Avalonia, so rebind after changes.
    public void Refresh()
    {
        grid.ItemsSource = null;
        grid.ItemsSource = view.Cast<DataRowView>().Select(v => new RowItem(v.Row)).ToList();
    }

    public void SelectRow(int index) =>
        grid.SelectedItems.Add(((System.Collections.IList)grid.ItemsSource!)[index]);

    public bool FinishEditing()
    {
        try
        {
            if (grid.CommitEdit(DataGridEditingUnit.Cell, true) && grid.CommitEdit(DataGridEditingUnit.Row, true))
                return true;
        }
        catch (Exception error) when (error is ConstraintException or ArgumentException
                                     or InvalidConstraintException or FormatException)
        {
            grid.CancelEdit();
            Status = "Error entering data: " + error.Message;
            return false;
        }
        Status = "Correct the highlighted cell before continuing.";
        return false;
    }

    private void AddRow()
    {
        if (!FinishEditing())
            return;
        try
        {
            DataRow row = table.NewRow();
            // A new row must point to an existing parent row.
            foreach (DataRelation relation in table.ParentRelations)
            {
                DataTable parent = relation.ParentTable;
                object? value = ParentValue?.Invoke(relation);
                if (value is null)
                {
                    if (parent.Rows.Count == 0)
                        throw new InvalidConstraintException($"Add a row to {parent.TableName} first.");
                    value = parent.Rows[0][relation.ParentColumns[0]];
                }
                row[relation.ChildColumns[0]] = value;
            }
            foreach (DataColumn c in table.Columns)
                if (row.IsNull(c) && c.DataType == typeof(string))
                    row[c] = c.Unique ? $"New {table.TableName} {row[table.PrimaryKey[0]]}" : "";
                else if (row.IsNull(c) && (c.DataType == typeof(int) || c.DataType == typeof(decimal)))
                    row[c] = Convert.ChangeType(0, c.DataType);
            table.Rows.Add(row);
            Refresh();
            grid.SelectedIndex = view.Count - 1;
            Status = $"Row added to {table.TableName}. Edit its cells in the table.";
        }
        catch (Exception error) when (error is ConstraintException or InvalidConstraintException
                                     or ArgumentException)
        {
            Status = "Error: " + error.Message;
        }
    }

    private void DeleteSelected()
    {
        if (!FinishEditing())
            return;
        var rows = grid.SelectedItems.OfType<RowItem>().Select(item => item.Row).ToArray();
        int deleted = 0;
        try
        {
            foreach (DataRow row in rows)
            {
                if (WhyCannotDelete?.Invoke(row) is string reason)
                {
                    Status = $"Deleted {deleted} row(s). The row cannot be deleted: {reason}.";
                    Refresh();
                    return;
                }
                row.Delete();
                deleted++;
            }
            Status = rows.Length == 0 ? "Select rows to delete." : $"Deleted {deleted} row(s).";
        }
        catch (InvalidConstraintException error)
        {
            // Delete rule None: Delete() refuses, so a customer with projects stays in the table.
            Status = $"Deleted {deleted} row(s). Cannot delete the rest: " + error.Message;
        }
        Refresh();
    }
}
