using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Api;
using TruckYard.Services;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NfeController(AppDbContext db, DocumentService documents) : ControllerBase
{
    [Authorize(Policy = "Operate")]
    [HttpPost("upload/{truckId}")]
    [RequestSizeLimit(DocumentService.MaxBytes + 65536)]
    public Task<IActionResult> UploadNfe(int truckId, IFormFile file, [FromQuery] int? expectedTripId, [FromQuery] Guid operationId,
        [FromForm] int? cargoId, [FromForm] string? accessKey) =>
        documents.Upload(truckId, expectedTripId, operationId, file, cargoId, accessKey).Respond(nfe => Ok(new NfeDto
        {
            AccessKey = nfe.AccessKey, Recipient = nfe.Recipient, CargoId = nfe.CargoId,
            Id = nfe.Id, TripId = nfe.TripId, UploadDate = nfe.UploadDate,
            FileName = nfe.FileName, TruckId = nfe.TruckId
        }));

    [HttpGet("truck/{truckId}")]
    public async Task<IActionResult> List(int truckId)
    {
        var files = await db.Nfes.Where(n => n.TruckId == truckId)
            .Select(n => new { n.Id, n.TripId, n.CargoId, n.AccessKey, n.Recipient, n.FileName, DownloadUrl = "/api/nfe/download/" + n.Id })
            .ToListAsync();
        return Ok(files);
    }

    [HttpGet("download/{id}")]
    public async Task<IActionResult> Download(int id)
    {
        var nfe = await db.Nfes.FindAsync(id);
        if (nfe == null) return NotFound();

        var fileBytes = await documents.Read(nfe, HttpContext.RequestAborted);
        if (fileBytes == null) return Conflict("Anexo indisponível. Peça ao administrador que confira a cópia de segurança.");
        return File(fileBytes, "application/octet-stream", nfe.FileName);
    }
}
