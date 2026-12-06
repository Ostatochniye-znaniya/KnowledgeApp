namespace KnowledgeApp.API.Contracts;

using System.ComponentModel.DataAnnotations;

public class StudyGroupRequest
{
    public string GroupNumber { get; set; } = null!;
    public int StudyProgramId { get; set; }
    [RegularExpression("bachelor|specialist|master")]
    public string? EducationLevel { get; set; }
}
