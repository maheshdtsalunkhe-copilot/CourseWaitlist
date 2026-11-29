using CourseEntity = CourseWaitlist.DAL.Entities.Course;
using LearnerEntity = CourseWaitlist.DAL.Entities.Learner;
using CourseWaitlist.BL;
using CourseWaitlist.DAL.Repositories;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddSingleton<ICourseRepository, InMemoryCourseRepository>();
builder.Services.AddSingleton<IEnrollmentService, EnrollmentService>();

var app = builder.Build();

SeedData(app.Services);
app.MapControllers();
app.UseSwagger();
app.UseSwaggerUI();
app.Run();

static void SeedData(IServiceProvider services)
{
    var timeProvider = services.GetRequiredService<TimeProvider>();
    var repository = services.GetRequiredService<ICourseRepository>();
    var now = timeProvider.GetUtcNow();

    repository.AddOrUpdateCourse(new CourseEntity
    {
        CourseId = "CS201",
        Title = "Advanced Computer Science",
        Capacity = 2,
        PrerequisiteCourseIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CS101" }
    });

    foreach (var learnerId in new[] { "L1", "L2", "L4" })
    {
        repository.AddOrUpdateLearner(new LearnerEntity
        {
            LearnerId = learnerId,
            FullName = learnerId,
            CompletedCourses = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
            {
                ["CS101"] = now.AddDays(-10)
            }
        });
    }

    repository.AddOrUpdateLearner(new LearnerEntity
    {
        LearnerId = "L3",
        FullName = "L3",
        CompletedCourses = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
        {
            ["CS101"] = now.AddDays(-25)
        }
    });

    repository.AddOrUpdateLearner(new LearnerEntity
    {
        LearnerId = "L_EXPIRED",
        FullName = "Expired Learner",
        CompletedCourses = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase)
        {
            ["CS101"] = now.AddDays(-35)
        }
    });
}

public partial class Program;
