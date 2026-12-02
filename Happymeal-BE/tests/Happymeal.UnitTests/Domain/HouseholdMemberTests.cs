using Happymeal.Common.Results;
using Happymeal.Domain;
using Happymeal.Domain.Params;

namespace Happymeal.UnitTests.Domain;

public class HouseholdMemberTests
{
    [Fact]
    public void Create_WhenEmailHasSpacesAndUpperCase_ShouldNormalizeEmail()
    {
        // Act
        var result = HouseholdMember.Create(Guid.CreateVersion7(), Household.DefaultId, new HouseholdMemberParams("  Ana@Example.COM "));

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Email.Should().Be("ana@example.com");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("@example.com")]
    [InlineData("ana@")]
    [InlineData("a@b@example.com")]
    [InlineData("an a@example.com")]
    public void Create_WhenEmailIsInvalid_ShouldReturnValidationError(string email)
    {
        // Act
        var result = HouseholdMember.Create(Guid.CreateVersion7(), Household.DefaultId, new HouseholdMemberParams(email));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Validation);
    }

    [Fact]
    public void Create_WhenEmailIsTooLong_ShouldReturnValidationError()
    {
        // Arrange
        var email = new string('a', HouseholdMember.EmailMaxLength) + "@example.com";

        // Act
        var result = HouseholdMember.Create(Guid.CreateVersion7(), Household.DefaultId, new HouseholdMemberParams(email));

        // Assert
        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Create_WhenIdIsEmpty_ShouldReturnValidationError()
    {
        // Act
        var result = HouseholdMember.Create(Guid.Empty, Household.DefaultId, new HouseholdMemberParams("ana@example.com"));

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error!.Type.Should().Be(ErrorType.Validation);
    }
}
