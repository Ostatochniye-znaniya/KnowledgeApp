using KnowledgeApp.Application.Services;
using Microsoft.Extensions.Options;

namespace KnowledgeApp.UnitTests.Services;

public class DevelopmentStudentDirectoryClientTests
{
    [Fact]
    public async Task GetStudentNamesAsync_ReturnsFixtureFor231338AndOtherGroups()
    {
        var client = CreateClient(new DevelopmentStudentDirectoryOptions());

        var firstGroup = await client.GetStudentNamesAsync("231-338", default);
        var otherGroup = await client.GetStudentNamesAsync("999-999", default);

        Assert.Equal(
            [
                "Тестов Иван Тестович",
                "Тестова Мария Тестовна",
                "Демо Алексей Тестович",
                "Демо Анна Тестовна",
                "Пример Пётр Примерович"
            ],
            firstGroup);
        Assert.Equal(firstGroup, otherGroup);
    }

    [Fact]
    public async Task GetStudentNamesAsync_RejectsBlankGroupName()
    {
        var client = CreateClient(new DevelopmentStudentDirectoryOptions());

        await Assert.ThrowsAsync<ArgumentException>(
            () => client.GetStudentNamesAsync(" ", default));
    }

    [Fact]
    public void Constructor_RejectsEmptyFixture()
    {
        Assert.Throws<InvalidOperationException>(() =>
            CreateClient(new DevelopmentStudentDirectoryOptions { Students = [" ", ""] }));
    }

    private static DevelopmentStudentDirectoryClient CreateClient(
        DevelopmentStudentDirectoryOptions options) =>
        new(Options.Create(options));
}
