namespace Compute.Services;

/// <summary>
/// Keeps the Jobs List filter, tab, and page state in memory for the current browser session.
/// </summary>
public class DashboardStateService
{
    public string SearchText { get; set; } = "";
    public string SelectedType { get; set; } = "";
    public string SelectedState { get; set; } = "";
    public bool OnlyMine { get; set; }
    public bool IsArchivedView { get; set; }
    public int CurrentPage { get; set; } = 1;
}
