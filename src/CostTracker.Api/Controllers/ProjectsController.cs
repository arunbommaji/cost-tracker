using CostTracker.Api.Data;
using CostTracker.Api.Dtos;
using CostTracker.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Controllers;

[Route("api/projects")]
public class ProjectsController(CostTrackerDb db) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create(CreateProjectRequest req, CancellationToken ct)
    {
        var project = new Project { Name = req.Name.Trim(), Budget = req.Budget };
        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);
        db.Audit("Project", project.Id, "Created", $"Budget {project.Budget}");
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = project.Id }, ProjectDto.From(project));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return project is null ? Missing("Project") : Ok(ProjectDto.From(project));
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var (p, size) = Paging(page, pageSize);
        var total = await db.Projects.CountAsync(ct);
        var items = await db.Projects.AsNoTracking().OrderBy(x => x.Id)
            .Skip((p - 1) * size).Take(size).ToListAsync(ct);
        return Ok(new Page<ProjectDto>(p, size, total, items.Select(ProjectDto.From).ToList()));
    }

    [HttpPost("{id:int}/cost-codes")]
    public async Task<IActionResult> AddCostCode(int id, CreateCostCodeRequest req, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.Id == id, ct)) return Missing("Project");

        var code = req.Code.Trim().ToUpperInvariant();
        if (await db.CostCodes.AnyAsync(c => c.ProjectId == id && c.Code == code, ct))
            return Conflict(new ProblemDetails { Status = 409, Detail = $"Cost code '{code}' already exists on this project." });

        var cc = new CostCode { ProjectId = id, Code = code, Description = req.Description ?? "", Budget = req.Budget };
        db.CostCodes.Add(cc);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost a race with a concurrent insert of the same code: the unique index is the source of truth.
            return Conflict(new ProblemDetails { Status = 409, Detail = $"Cost code '{code}' already exists on this project." });
        }
        db.Audit("CostCode", cc.Id, "Created", $"{code} budget {cc.Budget}");
        await db.SaveChangesAsync(ct);
        return Created($"/api/projects/{id}/cost-codes/{cc.Id}", CostCodeDto.From(cc));
    }

    [HttpGet("{id:int}/cost-codes")]
    public async Task<IActionResult> CostCodes(int id, CancellationToken ct)
    {
        var items = await db.CostCodes.AsNoTracking().Where(c => c.ProjectId == id).OrderBy(c => c.Code).ToListAsync(ct);
        return Ok(items.Select(CostCodeDto.From));
    }
}
