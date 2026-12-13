using ThreadFlow.WinForms.ApiClient;
using ThreadFlow.WinForms.Theme;

namespace ThreadFlow.WinForms;

/// <summary>
/// HR's reusable work schedules. A template is defined once, assigned to many employees from an
/// effective date, and reused by the daily roster to prefill expected hours. Assignments copy the
/// hours, so editing a template never rewrites a past attendance row or payroll run.
/// </summary>
public sealed partial class HumanResourcesForm
{
    private readonly Panel _schedulesPage = new();
    private readonly DataGridView _schedulesGrid = new();
    private readonly Label _schedulesHint = new();
    private readonly RoundedButton _newSchedule = MakePrimaryButton("New schedule");
    private readonly RoundedButton _editSchedule = MakeSecondaryButton("Edit");
    private readonly RoundedButton _assignSchedule = MakeSecondaryButton("Assign");
    private readonly SidebarNavButton _navSchedules = new("Work schedules", NavIcon.Clock);

    private WorkScheduleTemplateDto? SelectedSchedule() =>
        _schedulesGrid.CurrentRow?.DataBoundItem as WorkScheduleTemplateDto;

    private void BuildWorkSchedulesPage()
    {
        PreparePage(_schedulesPage);

        StyleGrid(_schedulesGrid);
        ConfigureSchedulesGrid();
        _schedulesGrid.SelectionChanged += (_, _) => UpdateScheduleActions();
        _schedulesGrid.CellDoubleClick += async (_, e) =>
        {
            if (e.RowIndex >= 0)
                await EditScheduleAsync();
        };

        _newSchedule.Size = new Size(150, ButtonHeight);
        _editSchedule.Size = new Size(84, ButtonHeight);
        _assignSchedule.Size = new Size(96, ButtonHeight);

        _newSchedule.Click += async (_, _) => await EditScheduleAsync();
        _editSchedule.Click += async (_, _) => await EditScheduleAsync(SelectedSchedule());
        _assignSchedule.Click += async (_, _) => await AssignScheduleAsync();

        _schedulesHint.Text = "Loading work schedules…";

        AddPage(
            _schedulesPage,
            MakeGridCard(_schedulesGrid),
            MakeFooter(_schedulesHint, _newSchedule, _editSchedule, _assignSchedule));
    }

    private void ConfigureSchedulesGrid()
    {
        const DataGridViewAutoSizeColumnMode fit = DataGridViewAutoSizeColumnMode.AllCells;
        const DataGridViewAutoSizeColumnMode fill = DataGridViewAutoSizeColumnMode.Fill;

        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.Name), "Schedule", fill, 180, 130, wrap: true);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.WorkDaysLabel), "Working days", fit, 130, 100);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.TimeText), "Hours", fit, 120, 100);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.BreakText), "Break", fit, 90, 70);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.AssignmentText), "Assigned", fit, 130, 100);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.ScheduledHoursText), "Scheduled", fit, 100, 85, alignRight: true);
        AddGridColumn(_schedulesGrid, nameof(WorkScheduleTemplateDto.StatusText), "Status", fit, 90, 80);
    }

    private async Task RefreshWorkSchedulesAsync()
    {
        try
        {
            var templates = await _payrollApi.GetWorkSchedulesAsync();
            _schedulesGrid.DataSource = null;
            _schedulesGrid.DataSource = templates;

            var active = templates.Count(template => template.IsActive);
            var assigned = templates.Sum(template => template.AssignedEmployees);
            _schedulesHint.Text = templates.Count == 0
                ? "No work schedules yet. Create one, then assign it to employees."
                : $"{templates.Count} schedule(s) · {active} active · {assigned} current assignment(s)";
        }
        catch (Exception exception)
        {
            SetHint(_schedulesHint, exception.Message, isError: true);
            _schedulesGrid.DataSource = null;
        }

        UpdateScheduleActions();
    }

    private void UpdateScheduleActions()
    {
        var selected = SelectedSchedule() is not null;
        _editSchedule.Enabled = selected;
        _assignSchedule.Enabled = SelectedSchedule() is { IsActive: true };
    }

    private async Task EditScheduleAsync(WorkScheduleTemplateDto? existing = null)
    {
        using var dialog = new WorkScheduleEditorDialog(existing, async command =>
        {
            try
            {
                await _payrollApi.SaveWorkScheduleAsync(command with { Id = existing?.Id });
                return null;
            }
            catch (Exception exception)
            {
                return exception.Message;
            }
        });

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await RefreshWorkSchedulesAsync();
            SetHint(
                _schedulesHint,
                existing is null
                    ? "Work schedule created. Assign it to employees to use it."
                    : "Work schedule updated. Assigned employees keep the hours they already have until a new assignment is made.",
                isError: false);
        }
    }

    private async Task AssignScheduleAsync()
    {
        if (SelectedSchedule() is not { } template)
            return;

        try
        {
            var options = await _payrollApi.GetAttendanceOptionsAsync();
            if (options.Employees.Count == 0)
            {
                SetHint(_schedulesHint, "There are no active employees to assign yet.", isError: true);
                return;
            }

            using var dialog = new AssignScheduleDialog(
                template,
                options.Employees,
                preselectedEmployeeId: null,
                async (employeeIds, from, to, note) =>
                {
                    try
                    {
                        var assigned = await _payrollApi.AssignWorkScheduleAsync(
                            template.Id,
                            new AssignWorkScheduleDto(employeeIds, from, to, note));
                        SetHint(
                            _schedulesHint,
                            $"{template.Name} assigned to {assigned} employee(s)" +
                            (from is DateTime start ? $" from {start:MMM d, yyyy}." : "."),
                            isError: false);
                        return null;
                    }
                    catch (Exception exception)
                    {
                        return exception.Message;
                    }
                });

            if (dialog.ShowDialog(this) == DialogResult.OK)
                await RefreshWorkSchedulesAsync();
        }
        catch (Exception exception)
        {
            SetHint(_schedulesHint, exception.Message, isError: true);
        }
    }

}
