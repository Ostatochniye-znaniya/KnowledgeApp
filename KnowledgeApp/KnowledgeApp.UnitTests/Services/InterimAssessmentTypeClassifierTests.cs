using KnowledgeApp.Application.Services;

namespace KnowledgeApp.UnitTests.Services;

public sealed class InterimAssessmentTypeClassifierTests
{
    [Theory]
    [InlineData("Зачёт", InterimAssessmentTypeClassifier.Credit)]
    [InlineData("незачёт", InterimAssessmentTypeClassifier.Credit)]
    [InlineData("не зачёт", InterimAssessmentTypeClassifier.Credit)]
    [InlineData("не зачтено", InterimAssessmentTypeClassifier.Credit)]
    [InlineData("2", InterimAssessmentTypeClassifier.Exam)]
    [InlineData("4", InterimAssessmentTypeClassifier.Exam)]
    [InlineData("5,0", InterimAssessmentTypeClassifier.Exam)]
    [InlineData("4+", InterimAssessmentTypeClassifier.Unknown)]
    public void Classify_MapsGradesToAssessmentType(string grade, string expected)
    {
        Assert.Equal(expected, InterimAssessmentTypeClassifier.Classify([grade]));
    }

    [Fact]
    public void Classify_ReportsMixedTypesInsteadOfGuessing()
    {
        Assert.Equal(InterimAssessmentTypeClassifier.Mixed,
            InterimAssessmentTypeClassifier.Classify(["зачёт", "5"]));
    }

    [Fact]
    public void Classify_ReturnsNullWhenNoGradesWereEntered()
    {
        Assert.Null(InterimAssessmentTypeClassifier.Classify([" ", ""]));
    }
}
