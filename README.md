
Assumptions & Policies

Before writing any code or prompting Copilot, lock in your rules so every prompt you write enforces the exact same behavior:
1. Prerequisite & 30-Day Expiration Policy: A learner is eligible only if all Course.PrerequisiteCourseIds exist in Learner.CompletedCourses (case-insensitive) and were completed within the last 30 days (1 month) (UtcNow - CompletedAt <= 30 days).
2. Waitlist Entry Policy: Learners with missing or expired (> 30 days) prerequisites are rejected immediately (PrerequisiteNotMet) and are never added to the waitlist.
3. Waitlist Promotion Policy (Skip & Retain): When an enrolled learner drops, scan the waitlist in FIFO order and re-evaluate prerequisite expiration at promotion time. If a waitlisted learner's prerequisite expired past 30 days while waiting, skip them (retaining their queue position) and promote the earliest eligible learner behind them.
4. Duplicate Enroll requests return AlreadyEnrolled or AlreadyWaitlisted without duplicating data. Duplicate Drop requests return NotEnrolled without triggering promotion.
5. Waitlist Drop Policy: Dropping while on the waitlist removes the learner from the waitlist cleanly without triggering promotion.
6. Concurrency Policy: Operations on a single course must execute atomically using a per-course SemaphoreSlim so parallel requests never exceed course capacity.

The active implementation in `src/CourseWaitlist/BL/EnrollmentService.cs` applies these policies:

1. **Course existence**: an unknown course returns `CourseNotFound`.
2. **Learner existence**: an unknown learner returns `LearnerNotFound`.
3. **Case-insensitive IDs**: course IDs and learner IDs are compared case-insensitively.
4. **Duplicate enrollment**: an enrolled learner receives `AlreadyEnrolled`.
5. **Duplicate waitlisting**: a waitlisted learner receives `AlreadyWaitlisted`.
6. **Prerequisites**: every prerequisite must have a completion timestamp for the learner.
7. **Prerequisite validity**: a completion is valid when it is not in the future and is no more than 30 days old. The boundary at exactly 30 days is valid.
8. **Missing or expired prerequisites**: the learner receives `PrerequisiteNotMet` and is not added to the waitlist.
9. **Available capacity**: an eligible learner is enrolled immediately and receives `Enrolled`.
10. **Full course**: an eligible learner is appended to the waitlist and receives `Waitlisted` with a one-based position.
11. **FIFO promotion**: dropping an enrolled learner scans the waitlist from the front and promotes the first learner whose prerequisites are still current.
12. **Expired waitlist entries**: an ineligible waitlisted learner remains on the waitlist; the service skips it and may promote a later eligible learner.
13. **Dropping an enrolled learner**: returns `Dropped`, with the promoted learner ID when promotion occurs.
14. **Dropping a waitlisted learner**: removes that learner and returns `NotEnrolled`; it does not promote anyone because no seat was freed.
15. **Dropping an unknown learner**: returns `NotEnrolled` without changing course state.
16. **Concurrency**: each course has its own `SemaphoreSlim`, so concurrent enroll/drop operations for the same course are serialized. Different courses can proceed independently.
17. **Time**: production uses `TimeProvider.System`; tests inject `FakeTimeProvider` so time-dependent rules are deterministic.

The code assumes that course capacity is configured correctly. There is no API endpoint for creating or editing courses and learners, and the current service does not validate negative capacity or blank IDs itself; the controller rejects blank route IDs and blank learner IDs for HTTP requests.

## Test cases

The tests are MSTest tests in `tests/CourseWaitlist.Tests/EnrollmentServiceTests.cs`. `CreateService` creates a fresh repository, a `FakeTimeProvider` fixed at `2026-01-31 12:00:00 UTC`, and a fresh active business service for isolation.

| Test | Purpose |
|---|---|
| `EnrollmentSucceedsWhenCapacityIsAvailableAndPrerequisiteIsCurrent` | Verifies that an existing learner with a prerequisite completed within 30 days is enrolled when a seat is available, and that the enrolled set is updated. |
| `MissingOrExpiredPrerequisiteBlocksEnrollmentWithoutWaitlisting` | Verifies both missing and 31-day-old prerequisites are rejected and neither learner is placed on the waitlist, even when the course is full. |
| `DuplicateEnrollRequestsReturnExpectedStatusesWithoutDuplicatingRecords` | Verifies repeated enrollment returns `AlreadyEnrolled`, repeated waitlisting returns `AlreadyWaitlisted`, and neither operation creates duplicate state. |
| `FullCourseAddsEligibleLearnersToWaitlistInFifoOrder` | Verifies eligible learners are assigned one-based waitlist positions and retained in arrival order when capacity is full. |
| `DroppingEnrolledLearnerPromotesEarliestEligibleWaitlistedLearner` | Verifies that dropping an enrolled learner promotes the first eligible waitlisted learner and leaves later waitlisted learners in order. |
| `ExpiredWaitlistedLearnerIsRetainedWhileNextEligibleLearnerIsPromoted` | Advances the fake clock to make the first waitlisted learner's prerequisite expire, then verifies that the expired learner is retained while the next eligible learner is promoted. |
| `InvalidOrRepeatedDropsReturnNotEnrolledWithoutCorruptingState` | Verifies unknown, successful, and repeated drops return the correct statuses and leave no stale enrollment or waitlist records. |
| `DroppingWaitlistedLearnerRemovesThemWithoutPromotion` | Verifies that removing a waitlisted learner changes only the waitlist and does not promote the next learner because course capacity was not freed. |
| `ParallelEnrollmentOnFiveSeatCourseProducesFiveEnrollmentsAndTwentyWaitlistedLearners` | Verifies per-course locking under 25 concurrent enrollment requests: exactly five enroll and the remaining twenty waitlist without corrupting counts. |
| `ControllerReturnsOkForSuccessfulRegistration` | Verifies the controller maps a successful service result to `OkObjectResult` (`200`). |
| `ControllerReturnsBadRequestForInvalidPrerequisite` | Verifies the controller maps `PrerequisiteNotMet` to `BadRequestObjectResult` (`400`). |
| `ControllerReturnsConflictForDuplicateRegistration` | Verifies the controller maps `AlreadyEnrolled` to `ConflictObjectResult` (`409`). |

The controller tests use `StubEnrollmentService` so they test HTTP status mapping independently from enrollment business rules.

## Reviewer setup and test execution

Reviewers can compile the solution and execute all tests locally with the .NET CLI or with Visual Studio.

### Required software

- Windows, macOS, or Linux.
- The **.NET 10 SDK**, not only the .NET runtime. The projects target `net10.0`.
- Git, if the solution is obtained from a source-control repository.
- Optional: Visual Studio with the ASP.NET and web development workload. Visual Studio must support the .NET 10 SDK.

No database, external service, Docker container, Azure subscription, or separate test server is required. The application uses an in-memory repository, and the test project restores its NuGet packages automatically.

### Verify the .NET installation

Open PowerShell, Terminal, or a Developer PowerShell window and run:

```powershell
dottenv --version
dotnet --list-sdks
```

The output must show an installed `10.0.xxx` SDK. The runtime alone is not sufficient because `dotnet build` and `dotnet test` require an SDK.

If the command is not recognized or no .NET 10 SDK is listed, install the .NET 10 SDK from the official Microsoft .NET download page and restart the terminal or Visual Studio.

### Obtain and open the solution

If reviewers use Git, they can clone the repository and change to its root directory:

```powershell
git clone <repository-url>
cd CourseWaitlist
```

The root directory is the directory containing `CourseWaitlist.slnx`, `src`, and `tests`. If the solution was provided as a ZIP file, extract it and open a terminal in that root directory.

### Restore dependencies

From the solution root, run:

```powershell
dotnet restore CourseWaitlist.slnx
```

This restores project references and test packages, including MSTest, the test SDK, the code-coverage collector, and `FakeTimeProvider` support. Internet access may be required on the first restore unless the packages are already available in the local NuGet cache.

### Compile the complete solution

```powershell
dotnet build CourseWaitlist.slnx --configuration Release --no-restore
```

A successful compilation must report zero errors. If restore was skipped, use:

```powershell
dotnet build CourseWaitlist.slnx --configuration Release
```

### Execute all test cases

```powershell
dotnet test tests/CourseWaitlist.Tests/CourseWaitlist.Tests.csproj --configuration Release --no-restore
```

Expected result:

```text
12 Tests (12 Passed, 0 Failed, 0 Skipped)
```

To run tests while also building required projects, omit `--no-restore`:

```powershell
dotnet test tests/CourseWaitlist.Tests/CourseWaitlist.Tests.csproj --configuration Release
```

### Run a specific test

Use the test name as a filter. For example:

```powershell
dotnet test tests/CourseWaitlist.Tests/CourseWaitlist.Tests.csproj --filter "FullyQualifiedName~ParallelEnrollmentOnFiveSeatCourseProducesFiveEnrollmentsAndTwentyWaitlistedLearners"
```

To run controller tests:

```powershell
dotnet test tests/CourseWaitlist.Tests/CourseWaitlist.Tests.csproj --filter "FullyQualifiedName~Controller"
```

### Run tests from Visual Studio

1. Open `CourseWaitlist.slnx` in Visual Studio.
2. Ensure the .NET 10 SDK is installed and recognized by Visual Studio.
3. Allow NuGet restore to finish, or select **Build > Restore NuGet Packages**.
4. Select **Build > Build Solution** and confirm the solution builds successfully.
5. Open **Test > Test Explorer**.
6. Select **Run All Tests**.
7. Confirm that all 12 tests pass.

The tests use MSTest and are discovered from `tests/CourseWaitlist.Tests`. They use `FakeTimeProvider`, so they do not depend on the reviewer's current date or time.

### Optional: run the API manually

The API is not required to run the unit tests. To start it for manual review:

```powershell
dotnet run --project src/CourseWaitlist.Api/CourseWaitlist.Api.csproj
```

Use the URL printed by ASP.NET Core. Replace `<port>` with the HTTP port shown in the application output:

```powershell
Invoke-RestMethod -Method Get -Uri "http://localhost:<port>/api/courses/CS201"

Invoke-RestMethod -Method Post `
  -Uri "http://localhost:<port>/api/courses/CS201/enroll" `
  -ContentType "application/json" `
  -Body '{"learnerId":"L1"}'
```

The seeded course has capacity for two learners. `L1`, `L2`, `L3`, and `L4` have current prerequisites at startup; `L_EXPIRED` should be rejected because its `CS101` completion is more than 30 days old.

## Open and test the API with Scalar

The API includes Scalar as an interactive OpenAPI UI. Scalar is the browser-based API reference and testing interface; it replaces the need to install a separate Swagger UI package for this sample.

Start the API from the solution root:

```powershell
dotnet run --project src/CourseWaitlist.Api/CourseWaitlist.Api.csproj
```

## HTTP API

Base route: `api/courses`

The API uses in-memory storage. Restart the API between independent scenarios to reset enrollment and waitlist state.

Configured development URLs:

- HTTPS: `https://localhost:52912`
- HTTP: `http://localhost:52913`

Swagger UI:

```text
https://localhost:52912/swagger
```

Swagger JSON:

```text
https://localhost:52912/swagger/v1/swagger.json
```

If the HTTPS development certificate is not trusted, use the HTTP URL or run:

```powershell
dotnet dev-certs https --trust
```

### Get a course

```http
GET /api/courses/{courseId}
```

Example: `https://localhost:52912/api/courses/CS201`

Expected results:

- Existing course: `200 OK`
- Unknown course: `404 Not Found`

Example response:

```json
{
  "courseId": "CS201",
  "title": "Advanced Computer Science",
  "capacity": 2,
  "prerequisiteCourseIds": ["CS101"],
  "enrolledLearnerIds": [],
  "waitlist": []
}
```

### Enroll a learner

```http
POST /api/courses/{courseId}/enroll
Content-Type: application/json
```

```json
{
  "learnerId": "L1"
}
```

Response mapping:

| Service status | HTTP status |
|---|---:|
| `Enrolled`, `Waitlisted` | 200 OK |
| `CourseNotFound`, `LearnerNotFound` | 404 Not Found |
| `AlreadyEnrolled`, `AlreadyWaitlisted` | 409 Conflict |
| `PrerequisiteNotMet` | 400 Bad Request |

### Drop a learner

```http
POST /api/courses/{courseId}/drop
Content-Type: application/json
```

```json
{
  "learnerId": "L1"
}
```

`Dropped` returns `200 OK`; `NotEnrolled` returns `400 Bad Request`. Missing or blank request data returns `400 Bad Request` before the service is called.

## Reviewer test scenarios

Use Swagger to execute these requests. Restart the API before each independent scenario.

### 1. Successful enrollment

`POST /api/courses/CS201/enroll`

```json
{
  "learnerId": "L1"
}
```

Expected: `200 OK`, status `Enrolled`.

### 2. Enroll a second learner

After enrolling `L1`, enroll `L2`.

Expected: `200 OK`, status `Enrolled`.

### 3. Duplicate enrollment

Enroll `L1` twice.

Expected: `409 Conflict`:

```json
{
  "status": "AlreadyEnrolled",
  "waitlistPosition": null,
  "promotedLearnerId": null
}
```

### 4. Add a learner to the waitlist

Enroll `L1` and `L2`, then enroll `L3`.

Expected: `200 OK`:

```json
{
  "status": "Waitlisted",
  "waitlistPosition": 1,
  "promotedLearnerId": null
}
```

### 5. Add a second learner to the waitlist

With `L1` and `L2` enrolled, enroll `L3`, then `L4`.

Expected for `L4`: `200 OK`, status `Waitlisted`, position `2`.

### 6. Duplicate waitlist request

After `L3` is waitlisted, enroll `L3` again.

Expected: `409 Conflict`, status `AlreadyWaitlisted`.

### 7. Missing learner

`POST /api/courses/CS201/enroll`

```json
{
  "learnerId": "UNKNOWN"
}
```

Expected: `404 Not Found`, status `LearnerNotFound`.

### 8. Missing course during enrollment

`POST /api/courses/UNKNOWN/enroll`

```json
{
  "learnerId": "L1"
}
```

Expected: `404 Not Found`, status `CourseNotFound`.

### 9. Expired prerequisite

`POST /api/courses/CS201/enroll`

```json
{
  "learnerId": "L_EXPIRED"
}
```

Expected: `400 Bad Request`:

```json
{
  "status": "PrerequisiteNotMet",
  "waitlistPosition": null,
  "promotedLearnerId": null
}
```

The learner is not enrolled and is not added to the waitlist.

### 10. Empty learner ID

`POST /api/courses/CS201/enroll`

```json
{
  "learnerId": ""
}
```

Expected: `400 Bad Request`.

### 11. Null request body

`POST /api/courses/CS201/enroll`

```json
null
```

Expected: `400 Bad Request`.

### 12. Drop an enrolled learner

Restart the API, enroll `L1`, then call `POST /api/courses/CS201/drop`:

```json
{
  "learnerId": "L1"
}
```

Expected: `200 OK`, status `Dropped`, and no promoted learner.

### 13. Drop a waitlisted learner

Restart the API, enroll `L1` and `L2`, waitlist `L3`, then drop `L3`.

Expected: `400 Bad Request`, status `NotEnrolled`. The current implementation also removes `L3` from the waitlist.

### 14. Drop a learner who is not enrolled or waitlisted

`POST /api/courses/CS201/drop`

```json
{
  "learnerId": "UNKNOWN"
}
```

Expected: `400 Bad Request`, status `NotEnrolled`.

### 15. Drop from a missing course

`POST /api/courses/UNKNOWN/drop`

```json
{
  "learnerId": "L1"
}
```

Expected: `404 Not Found`, status `CourseNotFound`.

### 16. Promote the first waitlisted learner

Restart the API and execute these requests in order:

1. Enroll `L1`.
2. Enroll `L2`.
3. Enroll `L3`; it becomes waitlisted at position `1`.
4. Drop `L1`.

Drop request:

`POST /api/courses/CS201/drop`

```json
{
  "learnerId": "L1"
}
```

Expected: `200 OK`:

```json
{
  "status": "Dropped",
  "waitlistPosition": null,
  "promotedLearnerId": "L3"
}
```

`L3` is removed from the waitlist and promoted into the course.

## Expected status summary

| Scenario | HTTP status |
|---|---:|
| Existing course | `200 OK` |
| Missing course | `404 Not Found` |
| Successful enrollment | `200 OK` |
| Duplicate enrollment | `409 Conflict` |
| Successful waitlisting | `200 OK` |
| Duplicate waitlisting | `409 Conflict` |
| Missing learner | `404 Not Found` |
| Expired prerequisite | `400 Bad Request` |
| Empty or null request | `400 Bad Request` |
| Successful drop | `200 OK` |
| Drop waitlisted learner | `400 Bad Request` |
| Drop non-enrolled learner | `400 Bad Request` |
| Drop from missing course | `404 Not Found` |
| Drop with waitlist promotion | `200 OK` |

## cURL examples

Use `-k` with HTTPS if the development certificate is not trusted.

```powershell
curl.exe -k https://localhost:52912/api/courses/CS201

curl.exe -k -X POST https://localhost:52912/api/courses/CS201/enroll `
  -H "Content-Type: application/json" `
  -d '{"learnerId":"L1"}'

curl.exe -k -X POST https://localhost:52912/api/courses/CS201/drop `
  -H "Content-Type: application/json" `
  -d '{"learnerId":"L1"}'

## Github Copilot Logs
  ChatLog1.md
  ChatLog2.md
