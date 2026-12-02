using KnowledgeApp.Application.Services;
using KnowledgeApp.API.Contracts;
using Microsoft.AspNetCore.Mvc;
using KnowledgeApp.Domain.Entities;

namespace KnowledgeApp.API.Controllers;

public class StudyGroupController : BaseController
{
    private readonly StudyGroupService _studyGroupService;

    public StudyGroupController(StudyGroupService studyGroupService)
    {
        _studyGroupService = studyGroupService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<StudyGroupResponse>>> GetAll()
    {
        var groups = await _studyGroupService.GetAllGroupsAsync();
        var response = groups.Select(g => new StudyGroupResponse
        {
            Id = g.Id,
            GroupNumber = g.GroupNumber,
            StudyProgramId = g.StudyProgramId,
            StudyForm = g.StudyForm,
            EducationLevel = g.EducationLevel,
            StudentIds = g.Students.Select(s => s.Id).ToList(),
            TestingIds = g.Testings.Select(t => t.Id).ToList()
        });

        return Ok(response);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<StudyGroupResponse>> GetById(int id)
    {
        var group = await _studyGroupService.GetGroupByIdAsync(id);
        if (group == null)
            return NotFound();

        var response = new StudyGroupResponse
        {
            Id = group.Id,
            GroupNumber = group.GroupNumber,
            StudyProgramId = group.StudyProgramId,
            StudyForm = group.StudyForm,
            EducationLevel = group.EducationLevel,
            StudentIds = group.Students.Select(s => s.Id).ToList(),
            TestingIds = group.Testings.Select(t => t.Id).ToList()
        };

        return Ok(response);
    }

    [HttpPost]
    public async Task<ActionResult> Create([FromBody] StudyGroupRequest request)
    {
        await _studyGroupService.CreateGroupAsync(new StudyGroupModel
        {
            GroupNumber = request.GroupNumber,
            StudyProgramId = request.StudyProgramId,
            StudyForm = string.IsNullOrEmpty(request.StudyForm) ? null : request.StudyForm,
            EducationLevel = string.IsNullOrEmpty(request.EducationLevel) ? null : request.EducationLevel
        });

        return CreatedAtAction(nameof(GetAll), null);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult> Update(int id, [FromBody] StudyGroupRequest request)
    {
        var group = await _studyGroupService.GetGroupByIdAsync(id);
        if (group == null)
            return NotFound();

        group.GroupNumber = request.GroupNumber;
        group.StudyProgramId = request.StudyProgramId;
        if (!string.IsNullOrEmpty(request.StudyForm)) group.StudyForm = request.StudyForm;
        if (!string.IsNullOrEmpty(request.EducationLevel)) group.EducationLevel = request.EducationLevel;

        await _studyGroupService.UpdateGroupAsync(group);
        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<ActionResult> Delete(int id)
    {
        var group = await _studyGroupService.GetGroupByIdAsync(id);
        if (group == null)
            return NotFound();

        await _studyGroupService.DeleteGroupAsync(id);
        return NoContent();
    }
}
