using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NfeController(AppDbContext db, IWebHostEnvironment environment) : ControllerBase
{
    [Authorize(Policy = "Operate")]
    [HttpPost("upload/{truckId}")]
    public async Task<IActionResult> UploadNfe(int truckId, IFormFile file, [FromQuery] int? expectedTripId = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest("Nenhum arquivo enviado");

        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null)
            return NotFound("Caminhão não encontrado");

        var folder = Path.Combine(environment.ContentRootPath, "uploads");
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid()}_{file.FileName}";
        var fullPath = Path.Combine(folder, fileName);

        var nfe = new Nfe
        {
            FileName = file.FileName,
            FilePath = fileName,
            TruckId = truckId
        };

        var saved = false;
        try
        {
            await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
                await file.CopyToAsync(stream);

            await using var transaction = await db.Database.BeginTransactionAsync();
            nfe.TripId = await db.OpenTripIdAsync(truckId);
            if (expectedTripId.HasValue && expectedTripId != (nfe.TripId ?? 0))
                return Conflict("A viagem mudou. Atualize o painel antes de enviar o documento.");

            db.Nfes.Add(nfe);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            saved = true;
        }
        finally
        {
            if (!saved) System.IO.File.Delete(fullPath);
        }
        var result = new NfeDto
        {
            Id = nfe.Id,
            FileName = nfe.FileName,
            FilePath = nfe.FilePath,
            TruckId = nfe.TruckId
        };

        return Ok(result);
    }

    [HttpGet("truck/{truckId}")]
    public async Task<IActionResult> List(int truckId)
    {
        var files = await db.Nfes.Where(n => n.TruckId == truckId)
            .Select(n => new { n.Id, n.TripId, n.FileName, DownloadUrl = "/api/nfe/download/" + n.Id })
            .ToListAsync();
        return Ok(files);
    }

    [HttpGet("download/{id}")]
    public async Task<IActionResult> Download(int id)
    {
        var nfe = await db.Nfes.FindAsync(id);
        if (nfe == null) return NotFound();

        var fullPath = Path.Combine(environment.ContentRootPath, "uploads", nfe.FilePath);

        var fileBytes = await System.IO.File.ReadAllBytesAsync(fullPath);
        return File(fileBytes, "application/octet-stream", nfe.FileName);
    }
}
