using FluentAssertions;
using FluentValidation.TestHelper;
using TaskFlow.Application.Features.Auth;
using TaskFlow.Application.Features.Projects;
using TaskFlow.Application.Features.Tasks;
using TaskFlow.Domain.Enums;

namespace TaskFlow.UnitTests.Validators;

public sealed class ValidatorTests
{
    [Theory]
    [InlineData("short1A")]      // too short
    [InlineData("alllowercase1")] // no uppercase
    [InlineData("ALLUPPERCASE1")] // no lowercase
    [InlineData("NoDigitsHere")]  // no digit
    public void Register_rejects_weak_passwords(string password)
    {
        var result = new RegisterRequestValidator().TestValidate(new RegisterRequest("a@b.test", "A", password));

        result.ShouldHaveValidationErrorFor(x => x.Password);
    }

    [Fact]
    public void Register_accepts_a_valid_request()
    {
        var result = new RegisterRequestValidator().TestValidate(new RegisterRequest("a@b.test", "Ann", "Secret123"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void SaveTask_requires_title_and_limits_its_length()
    {
        var validator = new SaveTaskRequestValidator();

        validator.TestValidate(new SaveTaskRequest("", null, TaskPriority.Low, null, null))
            .ShouldHaveValidationErrorFor(x => x.Title);
        validator.TestValidate(new SaveTaskRequest(new string('x', 201), null, TaskPriority.Low, null, null))
            .ShouldHaveValidationErrorFor(x => x.Title);
        validator.TestValidate(new SaveTaskRequest("Ok", null, (TaskPriority)42, null, null))
            .ShouldHaveValidationErrorFor(x => x.Priority);
    }

    [Fact]
    public void MoveTask_rejects_negative_position_and_unknown_status()
    {
        var result = new MoveTaskRequestValidator().TestValidate(new MoveTaskRequest((TaskItemStatus)9, -1));

        result.ShouldHaveValidationErrorFor(x => x.Position);
        result.ShouldHaveValidationErrorFor(x => x.Status);
    }

    [Fact]
    public void SaveProject_requires_name()
    {
        new SaveProjectRequestValidator().TestValidate(new SaveProjectRequest("  ", null))
            .ShouldHaveValidationErrorFor(x => x.Name);
    }
}
