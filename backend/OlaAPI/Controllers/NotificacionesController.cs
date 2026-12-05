using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OlaAPI.Helpers;
using OlaAPI.Services;
using OlaInfrastructure.Data;

namespace OlaAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NotificacionesController : ControllerBase
{
    private readonly OlaDbContext _context;

    public NotificacionesController(OlaDbContext context)
    {
        _context = context;
    }

    // GET: api/Notificaciones/alumno/5
    // Avisos sin leer de clases que todavía no pasaron, con los cupos actuales de cada clase.
    [HttpGet("alumno/{alumnoId}")]
    public async Task<ActionResult<IEnumerable<object>>> GetByAlumno(int alumnoId)
    {
        var hoy = TimeHelper.HoyArgentina();
        var notificaciones = await _context.Notificaciones
            .Include(n => n.Turno)
                .ThenInclude(t => t!.Taller)
            .Where(n => n.AlumnoId == alumnoId && !n.Leida
                     && (n.FechaClase == null || n.FechaClase >= hoy))
            .OrderByDescending(n => n.FechaCreacion)
            .Take(20)
            .ToListAsync();

        var resultado = new List<object>();
        foreach (var n in notificaciones)
        {
            int? cupos = null;
            if (n.Turno != null && n.FechaClase.HasValue)
                cupos = await LugarLiberadoService.CuposDisponiblesAsync(_context, n.Turno, n.FechaClase.Value);

            resultado.Add(new
            {
                n.Id,
                n.Tipo,
                n.Mensaje,
                n.TurnoId,
                n.FechaClase,
                n.FechaCreacion,
                CuposDisponibles = cupos,
                Turno = n.Turno != null ? new
                {
                    n.Turno.Id,
                    n.Turno.DiaSemana,
                    n.Turno.HoraInicio,
                    n.Turno.HoraFin,
                    TallerNombre = n.Turno.Taller?.Nombre
                } : null
            });
        }

        return Ok(resultado);
    }

    // POST: api/Notificaciones/5/leida
    [HttpPost("{id}/leida")]
    public async Task<IActionResult> MarcarLeida(int id)
    {
        var notificacion = await _context.Notificaciones.FindAsync(id);
        if (notificacion == null) return NotFound();

        notificacion.Leida = true;
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
