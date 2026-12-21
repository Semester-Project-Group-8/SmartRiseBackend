using Backend.Models;
using Backend.Services;
using Hangfire;

namespace Backend.Workers;

public class ReturnHeightJob
{
    private readonly DeskService _deskService;

    public ReturnHeightJob(DeskService deskService)
    {
        _deskService = deskService;
    }

    public async Task ExecuteAsync(Guid departmentId)
    {
            await _deskService.LiftDesksByDepartmentIdAsync(departmentId);
    }
}

public class ReturnHeightJobScheduler
{
    private readonly IRecurringJobManager _jobManager;

    public ReturnHeightJobScheduler(IRecurringJobManager jobManager)
    {
        _jobManager = jobManager;
    }
    public void ScheduleDepartment(Department department)
    {
        var jobId = $"department-lift-{department.Id}";

        if (department.EndTime == null)
        {
            _jobManager.RemoveIfExists(jobId);
            return;
        }

        _jobManager.AddOrUpdate<ReturnHeightJob>(
            jobId,
            job => job.ExecuteAsync(department.Id),
            Cron.Daily(
                department.EndTime.Value.Hour,
                department.EndTime.Value.Minute),
            new RecurringJobOptions
            {
                TimeZone = TimeZoneInfo.FindSystemTimeZoneById(
                    "Europe/Copenhagen")
            });
    }

    public void RemoveDepartment(int departmentId)
    {
        _jobManager.RemoveIfExists(
            $"department-lift-{departmentId}");
    }
}