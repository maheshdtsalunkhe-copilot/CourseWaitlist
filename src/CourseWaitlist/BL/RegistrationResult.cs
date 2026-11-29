namespace CourseWaitlist.BL;

public sealed record RegistrationResult(
    RegistrationStatus Status,
    int? WaitlistPosition = null,
    string? PromotedLearnerId = null);
