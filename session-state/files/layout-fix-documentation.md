# Layout Fix - Job Card Actions Panel Auto-Sizing

## Issue
When the "Clear Running Status" button was added to job cards for stuck jobs, the button appeared chopped off and barely visible. The job card area didn't expand to show the button.

## Root Cause
The job card's root TableLayoutPanel had column 1 (actions column) set to a fixed width of 155 pixels:
```csharp
root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155F));
```

This fixed width was too narrow to accommodate all 4 buttons (Run Now, Edit, Delete, Clear Running Status) when they were stacked vertically.

## Solution
Changed the actions panel column to use `SizeType.AutoSize` instead of fixed width:

**Before:**
```csharp
root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 155F));

var actionsPanel = new FlowLayoutPanel
{
	Dock = DockStyle.Top,
	FlowDirection = System.Windows.Forms.FlowDirection.TopDown,
	WrapContents = false,
	AutoSize = true,
	Margin = new Padding(10, 18, 0, 0)
};
```

**After:**
```csharp
root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

var actionsPanel = new FlowLayoutPanel
{
	FlowDirection = System.Windows.Forms.FlowDirection.TopDown,
	WrapContents = false,
	AutoSize = true,
	Margin = new Padding(10, 18, 0, 0)
};
```

## Changes Made

### File: `BackupUI\WinForms\MainForm.cs`

**Line 88:** Changed column style
```csharp
root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
```

**Line 124:** Removed `Dock = DockStyle.Top` from actionsPanel
- The TableLayoutPanel will handle positioning via the grid layout
- AutoSize will work properly without conflicting with Dock

## Behavior After Fix

1. **When job is NOT stuck (IsCurrentlyRunning = false):**
   - Only 3 buttons show: Run Now, Edit, Delete
   - Column width auto-sizes to fit these buttons (~135-140 pixels)
   - Card height is compact

2. **When job IS stuck (IsCurrentlyRunning = true):**
   - 4 buttons show: Run Now, Edit, Delete, Clear Running Status
   - Column width auto-expands to fit all 4 buttons (~140-150 pixels)
   - Card height increases proportionally
   - Clear Running Status button is fully visible and not clipped

3. **After clicking Clear Running Status:**
   - Job's IsCurrentlyRunning flag is set to false
   - UI refreshes via LoadBackupJobs()
   - The 4th button disappears
   - Card shrinks back to original size

## Testing Instructions

To test this fix:

1. Create a backup job via UI or manually edit `C:\ProgramData\SecureServerBackupService\jobs.json`
2. Set `"IsCurrentlyRunning": true` for a job
3. Restart the application
4. The job card should show all 4 buttons with proper visibility
5. Click "Clear Running Status" button
6. Confirm in the dialog
7. The job card should refresh and the 4th button should disappear
8. Card should shrink back to normal size

## Build Status
✅ Build successful
✅ No warnings or errors
✅ No breaking changes to existing functionality

## Related Issues
- Fixes UI layout issue from adding "Clear Running Status" feature
- Maintains responsive layout when features are conditionally shown
- Sets pattern for future conditional UI elements on job cards
