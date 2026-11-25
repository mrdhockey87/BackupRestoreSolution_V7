# RestoreItemSelectionForm DataGridView Enhancement - Version 7.4.12.23

## Changes Made

### 1. Replaced ListBox with DataGridView
- **Before:** Simple ListBox displaying only file paths as strings
- **After:** DataGridView with multiple columns showing full BackupFileEntry details

### 2. DataGridView Columns

The DataGridView now displays the following columns:

| Column | Type | Description |
|--------|------|-------------|
| **Selected** | Checkbox | Toggles selection state for each item |
| **File Path** | Text (Read-Only) | RelativePath from BackupFileEntry |
| **Size** | Text (Read-Only) | Formatted file/folder size (B, KB, MB, GB, TB) |
| **Type** | Text (Read-Only) | "Folder" or "File" based on IsDirectory flag |

### 3. User Interface Changes

#### Checkbox Column
- Located at the leftmost column
- Clicking checkbox toggles item selection
- Unchecked by default
- Tracks which items user wants to restore

#### Select All / Unselect All Buttons
- **Location:** Bottom left of form
- **Select All Button:** Checks all checkboxes in grid
- **Unselect All Button:** Unchecks all checkboxes in grid
- **Spacing:** Equal to button width between buttons and Next button (84px)
- **Layout:**
  ```
  [Select All] [spacing-84px] [Unselect All] [spacing-84px] ... [Next] [Cancel]
  ```

### 4. File Size Formatting

New `FormatFileSize()` helper method converts bytes to human-readable format:
```
Bytes          Example
< 1024         "512 B"
1024-1MB       "256 KB"
1MB-1GB        "10.5 MB"
1GB-1TB        "2.3 GB"
> 1TB          "1.5 TB"
```

### 5. Selection Handling

#### Getting Selected Items
```csharp
List<string> selectedItems = new List<string>();
foreach (DataGridViewRow row in itemsDataGridView.Rows)
{
	if (row.Cells["Selected"].Value is true)
	{
		string path = row.Cells["RelativePath"].Value?.ToString() ?? string.Empty;
		if (!string.IsNullOrWhiteSpace(path))
		{
			selectedItems.Add(path);
		}
	}
}
```

#### Select All Implementation
```csharp
private void SelectAllButton_Click(object? sender, EventArgs e)
{
	foreach (DataGridViewRow row in itemsDataGridView!.Rows)
	{
		row.Cells["Selected"].Value = true;
	}
}
```

#### Unselect All Implementation
```csharp
private void UnselectAllButton_Click(object? sender, EventArgs e)
{
	foreach (DataGridViewRow row in itemsDataGridView!.Rows)
	{
		row.Cells["Selected"].Value = false;
	}
}
```

## DataGridView Configuration

```csharp
// Properties set in Designer
itemsDataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
itemsDataGridView.AllowUserToAddRows = false;
itemsDataGridView.AllowUserToDeleteRows = false;
itemsDataGridView.AllowUserToResizeRows = false;
itemsDataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
itemsDataGridView.CellValueChanged += ItemsDataGridView_CellValueChanged;
```

## Code Changes

### Files Modified
1. **RestoreItemSelectionForm.Designer.cs**
   - Replaced `ListBox itemsListBox` with `DataGridView itemsDataGridView`
   - Added `selectAllButton` and `unselectAllButton`
   - Adjusted button positioning and anchoring

2. **RestoreItemSelectionForm.cs**
   - Changed `allItems` from `List<string>` to `List<BackupFileEntry>`
   - Replaced `itemsListBox.Items.Add()` with `itemsDataGridView.Rows.Add()`
   - Added `InitializeDataGridViewColumns()` method
   - Implemented `SelectAllButton_Click()` and `UnselectAllButton_Click()`
   - Added `FormatFileSize()` helper method
   - Updated `ConfirmSelection()` to read from DataGridView checkboxes
   - Added `ItemsDataGridView_CellValueChanged()` event handler

3. **VersionClass.cs**
   - Updated version to 7.4.12.23
   - Added changelog entry

4. **Directory.Build.props**
   - Updated ProductVersion to 7.4.12.23

## User Experience Improvements

✅ **More Information Visible** - Users can see file sizes and types before selection  
✅ **Easier Selection** - Checkboxes provide clear visual feedback  
✅ **Bulk Operations** - Select All/Unselect All buttons reduce manual clicks  
✅ **Better UX** - File sizes are human-readable, not raw byte counts  
✅ **Professional UI** - DataGridView provides standard grid interface  

## Backward Compatibility

The public interface remains compatible:
- `SelectedItems` property still returns `IReadOnlyList<string>` with paths
- Calling code doesn't need to change
- Form behavior is the same, just better UI

## Testing Recommendations

1. Load a backup with files of varying sizes
2. Test checkbox toggling for individual items
3. Test Select All button (should check all rows)
4. Test Unselect All button (should uncheck all rows)
5. Click Next with no items selected (should show warning)
6. Click Next with items selected (should proceed)
7. Verify file sizes display correctly (KB, MB, GB, etc.)
8. Verify folder vs file type displays correctly

## Version Information
- **Version:** 7.4.12.23
- **Date:** 11/25/2026
- **Build Status:** ✅ Successful
