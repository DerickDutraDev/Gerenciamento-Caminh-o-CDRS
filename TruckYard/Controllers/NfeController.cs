using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NfeController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;

    public NfeController(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    [HttpPost("upload/{truckId}")]
    public async Task<IActionResult> UploadNfe(int truckId, IFormFile file, [FromQuery] int? expectedTripId = null)
    {
        if (file == null || file.Length == 0)
            return BadRequest("Nenhum arquivo enviado");

        var truck = await _db.Trucks.FindAsync(truckId);
        if (truck == null)
            return NotFound("Caminhão não encontrado");

        var folder = Path.Combine(_env.ContentRootPath, "uploads");
        if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

        var fileName = $"{Guid.NewGuid()}_{file.FileName}";
        var fullPath = Path.Combine(folder, fileName);

        var tripId = await _db.Trips.Where(t => t.TruckId == truckId && t.CompletedAt == null)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync();
        if (expectedTripId.HasValue && expectedTripId != (tripId ?? 0))
            return Conflict("A viagem mudou. Atualize o painel antes de enviar o documento.");
        var nfe = new Nfe
        {
            FileName = file.FileName,
            FilePath = fileName,
            TripId = tripId,
            TruckId = truckId
        };

        try
        {
            await using (var stream = new FileStream(fullPath, FileMode.CreateNew))
                await file.CopyToAsync(stream);

            _db.Nfes.Add(nfe);
            await _db.SaveChangesAsync();
        }
        catch
        {
            System.IO.File.Delete(fullPath);
            throw;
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
        var files = await _db.Nfes.Where(n => n.TruckId == truckId)
            .Select(n => new { n.Id, n.TripId, n.FileName, DownloadUrl = "/api/nfe/download/" + n.Id })
            .ToListAsync();
        return Ok(files);
    }

    [HttpGet("download/{id}")]
    public async Task<IActionResult> Download(int id)
    {
        var nfe = await _db.Nfes.FindAsync(id);
        if (nfe == null) return NotFound();

        var fullPath = Path.Combine(_env.ContentRootPath, "uploads", nfe.FilePath);

        var fileBytes = await System.IO.File.ReadAllBytesAsync(fullPath);
        return File(fileBytes, "application/octet-stream", nfe.FileName);
    }
}





