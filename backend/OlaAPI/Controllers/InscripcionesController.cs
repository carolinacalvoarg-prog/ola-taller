using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OlaCore.Models;
using OlaInfrastructure.Data;
using OlaAPI.Helpers;
using OlaAPI.Services;

namespace OlaAPI.Controllers;

public class CreateInscripcionDto
{
    public int AlumnoId { get; set; }
    public int TurnoId { get; set; }
}

public class CreateRecuperacionDto
{
    public int AlumnoId { get; set; }
    public int TurnoId { get; set; }
    public DateTime Fecha { get; set; }
}

public class CancelarProximasDto
{
    public int InscripcionId { get; set; }
    public int Cantidad { get; set; } = 1;
    public DateTime? Fecha { get; set; }
}

[ApiController]
[Route("api/[controller]")]
public class InscripcionesController : ControllerBase
{
    private readonly OlaDbContext _context;
    private readonly LugarLiberadoService _lugarLiberado;

    public InscripcionesController(OlaDbContext context, LugarLiberadoService lugarLiberado)
    {
        _context = context;
        _lugarLiberado = lugarLiberado;
    }

    /// <summary>Fecha límite (exclusiva) hasta la que se muestran y se pueden cancelar clases:
    /// mes actual + los próximos N meses (config MesesAnticipacionCancelacion, default 3).</summary>
    private async Task<DateTime> GetHastaCancelacionAsync(DateTime desde)
    {
        var valor = await _context.ConfiguracionesSistema
            .Where(c => c.Clave == "MesesAnticipacionCancelacion")
            .Select(c => c.Valor)
            .FirstOrDefaultAsync();
        var meses = int.TryParse(valor, out var m) ? Math.Clamp(m, 1, 12) : 3;
        return new DateTime(desde.Year, desde.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(meses + 1);
    }

    private const string ClaveHorasAnticipacion = "HorasAnticipacionCancelacion";
    private const int HorasAnticipacionPorDefecto = 24;

    /// <summary>Horas mínimas de anticipación para que una cancelación sume (o devuelva) una clase a recuperar.</summary>
    private async Task<int> GetHorasAnticipacionAsync()
    {
        var config = await _context.ConfiguracionesSistema.FirstOrDefaultAsync(c => c.Clave == ClaveHorasAnticipacion);
        return config != null && int.TryParse(config.Valor, out var horas) && horas >= 0
            ? horas
            : HorasAnticipacionPorDefecto;
    }

    /// <summary>Fecha y hora (Argentina) en que empieza la clase.</summary>
    private static DateTime InicioClase(DateTime fecha, TimeSpan horaInicio) =>
        DateTime.SpecifyKind(fecha.Date + horaInicio, DateTimeKind.Unspecified);

    /// <summary>
    /// Si el alumno tiene inscripción activa en el turno y una ausencia para esa fecha, la "des-cancela"
    /// (vuelve a ocupar su lugar). Devuelve null si no hay nada que des-cancelar.
    /// </summary>
    private async Task<ActionResult<object>?> TryDesCancelarAsync(Alumno alumno, CreateRecuperacionDto dto)
    {
        var fechaClase = DateTime.SpecifyKind(dto.Fecha.Date, DateTimeKind.Utc);
        var fechaSiguiente = fechaClase.AddDays(1);

        var inscripcionPropia = await _context.Inscripciones
            .Include(i => i.Turno)
            .FirstOrDefaultAsync(i => i.AlumnoId == dto.AlumnoId && i.TurnoId == dto.TurnoId && i.Activa);
        if (inscripcionPropia == null)
            return null;

        var ausencia = await _context.AusenciasProgramadas
            .FirstOrDefaultAsync(a => a.InscripcionId == inscripcionPropia.Id
                && a.Fecha >= fechaClase && a.Fecha < fechaSiguiente);
        if (ausencia == null)
            return BadRequest("El alumno ya está inscripto en este turno para esa fecha.");

        // Si la cancelación sumó una clase a recuperar, volver a la clase la consume.
        if (ausencia.GeneraRecuperacion && alumno.ClasesPendientesRecuperar <= 0)
            return BadRequest("El alumno no tiene clases pendientes de recuperar.");

        // El lugar liberado pudo haberlo ocupado otra persona: verificar cupo.
        var turno = inscripcionPropia.Turno!;
        var inscripcionesActivas = await _context.Inscripciones
            .CountAsync(i => i.TurnoId == dto.TurnoId && i.Activa);
        var ausenciasEnFecha = await _context.AusenciasProgramadas
            .Include(a => a.Inscripcion)
            .CountAsync(a => a.Inscripcion!.TurnoId == dto.TurnoId
                          && a.Inscripcion.Activa
                          && a.Fecha >= fechaClase && a.Fecha < fechaSiguiente);
        var recuperacionesEnFecha = await _context.RecuperacionesProgramadas
            .CountAsync(r => r.TurnoId == dto.TurnoId && r.Fecha >= fechaClase && r.Fecha < fechaSiguiente);
        if (turno.CuposMaximos - inscripcionesActivas + ausenciasEnFecha - recuperacionesEnFecha <= 0)
            return BadRequest("Ya no hay lugar en esta clase.");

        _context.AusenciasProgramadas.Remove(ausencia);
        if (ausencia.GeneraRecuperacion)
            alumno.ClasesPendientesRecuperar--;

        _context.Actividades.Add(new Actividad
        {
            Tipo = "recuperacion",
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId,
            Fecha = DateTime.UtcNow,
            FechaClase = fechaClase
        });

        await _context.SaveChangesAsync();

        return Ok(new
        {
            Id = 0,
            dto.AlumnoId,
            dto.TurnoId,
            Fecha = fechaClase,
            FechaRegistro = DateTime.UtcNow,
            ClasesPendientesRecuperar = alumno.ClasesPendientesRecuperar
        });
    }

    /// <summary>Obtiene las próximas N fechas de clase para un turno, excluyendo días sin clase y (opcional) ausencias de la inscripción.</summary>
    private async Task<List<DateTime>> GetProximasFechasClaseAsync(int turnoId, int? inscripcionId, DateTime desde, int cantidad)
    {
        var turno = await _context.Turnos.FindAsync(turnoId);
        if (turno == null) return new List<DateTime>();

        // Limitar a mes actual + los próximos N meses configurados
        var hasta = await GetHastaCancelacionAsync(desde);
        var diasSinClase = await _context.DiasSinClase
            .Where(d => d.Fecha >= desde && d.Fecha < hasta)
            .Select(d => d.Fecha.Date)
            .ToListAsync();
        var diasSinClaseSet = new HashSet<DateTime>(diasSinClase);

        var ausenciasSet = new HashSet<DateTime>();
        if (inscripcionId.HasValue)
        {
            var ausencias = await _context.AusenciasProgramadas
                .Where(a => a.InscripcionId == inscripcionId.Value && a.Fecha >= desde)
                .Select(a => a.Fecha.Date)
                .ToListAsync();
            ausenciasSet = new HashSet<DateTime>(ausencias);
        }

        // Si el turno usa fechas manuales, devolver solo esas fechas
        if (turno.UsarFechasManuales)
        {
            var fechasManuales = await _context.TurnoFechas
                .Where(f => f.TurnoId == turnoId && f.Fecha >= desde && f.Fecha < hasta)
                .OrderBy(f => f.Fecha)
                .Select(f => f.Fecha.Date)
                .ToListAsync();

            return fechasManuales
                .Where(f => !diasSinClaseSet.Contains(f) && !ausenciasSet.Contains(f))
                .Take(cantidad)
                .ToList();
        }

        // Calcular fechas por día de semana recurrente
        var diaSemana = (int)turno.DiaSemana;
        var resultados = new List<DateTime>();
        var actual = desde.Date;
        // Primer día de la semana que coincide con el turno (hoy o después)
        var diaActual = (int)actual.DayOfWeek;
        var diasSumar = (diaSemana - diaActual + 7) % 7;
        // Si es hoy, incluir solo si la clase aún no terminó (hora Argentina)
        var ahoraArgentina = TimeHelper.AhoraArgentina();
        if (diasSumar == 0 && ahoraArgentina.TimeOfDay >= turno.HoraFin)
            diasSumar = 7;
        actual = actual.AddDays(diasSumar);

        while (resultados.Count < cantidad && actual < hasta)
        {
            if (!diasSinClaseSet.Contains(actual) && !ausenciasSet.Contains(actual))
                resultados.Add(actual);
            actual = actual.AddDays(7);
        }

        return resultados.Take(cantidad).ToList();
    }

    // POST: api/Inscripciones
    [HttpPost]
    public async Task<ActionResult<Inscripcion>> PostInscripcion(CreateInscripcionDto dto)
    {
        var inscripcion = new Inscripcion
        {
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId
        };
        // Verificar que el turno existe y está activo
        var turno = await _context.Turnos
            .Include(t => t.Inscripciones.Where(i => i.Activa))
            .FirstOrDefaultAsync(t => t.Id == inscripcion.TurnoId);

        if (turno == null || !turno.Activo)
        {
            return BadRequest("El turno no existe o no está activo.");
        }

        // Verificar cupos disponibles
        var cuposOcupados = turno.Inscripciones.Count;
        if (cuposOcupados >= turno.CuposMaximos)
        {
            return BadRequest("No hay cupos disponibles para este turno.");
        }

        // Verificar que el alumno no esté ya inscrito en este turno
        var inscripcionExistente = await _context.Inscripciones
            .AnyAsync(i => i.AlumnoId == inscripcion.AlumnoId && 
                          i.TurnoId == inscripcion.TurnoId && 
                          i.Activa);

        if (inscripcionExistente)
        {
            return BadRequest("El alumno ya está inscrito en este turno.");
        }

        inscripcion.FechaInscripcion = DateTime.UtcNow;
        inscripcion.Activa = true;

        _context.Inscripciones.Add(inscripcion);

        // Registrar actividad
        _context.Actividades.Add(new Actividad
        {
            Tipo = "inscripcion",
            AlumnoId = inscripcion.AlumnoId,
            TurnoId = inscripcion.TurnoId,
            Fecha = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();

        // Retornar un objeto simple para evitar referencias circulares
        var result = new
        {
            inscripcion.Id,
            inscripcion.AlumnoId,
            inscripcion.TurnoId,
            inscripcion.FechaInscripcion,
            inscripcion.Activa
        };

        return CreatedAtAction(nameof(GetInscripcion), new { id = inscripcion.Id }, result);
    }

    // GET: api/Inscripciones/5
    [HttpGet("{id}")]
    public async Task<ActionResult<Inscripcion>> GetInscripcion(int id)
    {
        var inscripcion = await _context.Inscripciones
            .Include(i => i.Alumno)
            .Include(i => i.Turno)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (inscripcion == null)
        {
            return NotFound();
        }

        return inscripcion;
    }

    // DELETE: api/Inscripciones/5
    [HttpDelete("{id}")]
    public async Task<IActionResult> CancelarInscripcion(int id)
    {
        var inscripcion = await _context.Inscripciones
            .Include(i => i.Alumno)
            .FirstOrDefaultAsync(i => i.Id == id);
        if (inscripcion == null)
        {
            return NotFound();
        }

        inscripcion.Activa = false;

        // Incrementar clases pendientes de recuperar para el alumno
        if (inscripcion.Alumno != null)
        {
            inscripcion.Alumno.ClasesPendientesRecuperar++;
        }

        // Registrar actividad
        _context.Actividades.Add(new Actividad
        {
            Tipo = "cancelacion",
            AlumnoId = inscripcion.AlumnoId,
            TurnoId = inscripcion.TurnoId,
            Fecha = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();

        return NoContent();
    }

    // POST: api/Inscripciones/recuperacion
    [HttpPost("recuperacion")]
    public async Task<ActionResult<object>> InscribirRecuperacion(CreateRecuperacionDto dto)
    {
        // Verificar que el alumno tiene clases pendientes de recuperar
        var alumno = await _context.Alumnos.FindAsync(dto.AlumnoId);
        if (alumno == null)
            return NotFound("Alumno no encontrado.");

        // Volver a una clase propia cancelada ("des-cancelar") no pasa por la validación de recuperaciones.
        var desCancelacion = await TryDesCancelarAsync(alumno, dto);
        if (desCancelacion != null)
            return desCancelacion;

        if (alumno.ClasesPendientesRecuperar <= 0)
            return BadRequest("El alumno no tiene clases pendientes de recuperar.");

        // Verificar que el turno existe y está activo
        var turno = await _context.Turnos
            .Include(t => t.Inscripciones.Where(i => i.Activa))
            .FirstOrDefaultAsync(t => t.Id == dto.TurnoId);

        if (turno == null || !turno.Activo)
            return BadRequest("El turno no existe o no está activo.");

        // Validación por taller: si el turno pertenece a un taller, el alumno debe
        // tener clases pendientes en ese taller o en alguno con permiso de recuperar aquí
        if (turno.TallerId.HasValue)
        {
            // Obtener los talleres fuente que tienen permiso de recuperar en este taller
            var talleresPermitidosFuente = await _context.TalleresRecuperacionPermitida
                .Where(p => p.TallerPermitidoId == turno.TallerId.Value)
                .Select(p => p.TallerId)
                .ToListAsync();

            // El grupo incluye el propio taller + todos los que tienen permiso de recuperar aquí
            var grupoTallerIds = talleresPermitidosFuente
                .Append(turno.TallerId.Value)
                .ToList();

            var ausenciasEnGrupo = await _context.AusenciasProgramadas
                .Include(a => a.Inscripcion)
                    .ThenInclude(i => i!.Turno)
                .CountAsync(a => a.Inscripcion!.AlumnoId == dto.AlumnoId
                               && a.GeneraRecuperacion
                               && a.Inscripcion.Activa
                               && a.Inscripcion.Turno!.TallerId.HasValue
                               && grupoTallerIds.Contains(a.Inscripcion.Turno.TallerId!.Value));

            var recuperacionesEnGrupo = await _context.RecuperacionesProgramadas
                .Include(r => r.Turno)
                .CountAsync(r => r.AlumnoId == dto.AlumnoId
                               && r.Turno!.TallerId.HasValue
                               && grupoTallerIds.Contains(r.Turno.TallerId!.Value));

            if (ausenciasEnGrupo - recuperacionesEnGrupo <= 0)
            {
                // El crédito puede venir de una baja de inscripción (no crea AusenciaProgramada).
                // Si el alumno tiene inscripción activa en el grupo, el contador global ya validó que hay créditos.
                var tieneInscripcionActivaEnGrupo = await _context.Inscripciones
                    .Include(i => i.Turno)
                    .AnyAsync(i => i.AlumnoId == dto.AlumnoId
                                && i.Activa
                                && i.Turno!.TallerId.HasValue
                                && grupoTallerIds.Contains(i.Turno.TallerId!.Value));

                if (!tieneInscripcionActivaEnGrupo)
                    return BadRequest("No tenés clases pendientes de recuperar en este taller.");
            }
        }

        var fechaRecuperacion = DateTime.SpecifyKind(dto.Fecha.Date, DateTimeKind.Utc);
        var fechaSiguiente = fechaRecuperacion.AddDays(1);


        // Verificar que no exista ya una recuperación para este alumno/turno/fecha
        var yaExiste = await _context.RecuperacionesProgramadas
            .AnyAsync(r => r.AlumnoId == dto.AlumnoId && r.TurnoId == dto.TurnoId && r.Fecha == fechaRecuperacion);
        if (yaExiste)
            return BadRequest("Ya tienes una recuperación programada para este turno en esa fecha.");

        // Calcular cupos disponibles para esa fecha específica
        var inscripcionesActivas = turno.Inscripciones.Count;
        var ausenciasEnFecha = await _context.AusenciasProgramadas
            .Include(a => a.Inscripcion)
            .CountAsync(a => a.Inscripcion!.TurnoId == dto.TurnoId
                          && a.Inscripcion.Activa
                          && a.Fecha >= fechaRecuperacion && a.Fecha < fechaSiguiente);
        var recuperacionesEnFecha = await _context.RecuperacionesProgramadas
            .CountAsync(r => r.TurnoId == dto.TurnoId && r.Fecha >= fechaRecuperacion && r.Fecha < fechaSiguiente);

        var cuposDisponibles = turno.CuposMaximos - inscripcionesActivas + ausenciasEnFecha - recuperacionesEnFecha;
        if (cuposDisponibles <= 0)
            return BadRequest("No hay cupos disponibles para esa fecha.");

        // Crear la recuperación puntual (NO una inscripción permanente)
        var recuperacion = new RecuperacionProgramada
        {
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId,
            Fecha = fechaRecuperacion,
            FechaRegistro = DateTime.UtcNow
        };

        _context.RecuperacionesProgramadas.Add(recuperacion);
        alumno.ClasesPendientesRecuperar--;

        // Si tenía un aviso de lugar liberado para esta clase, ya no hace falta mostrarlo
        var avisos = await _context.Notificaciones
            .Where(n => n.AlumnoId == dto.AlumnoId && n.TurnoId == dto.TurnoId && !n.Leida
                     && n.FechaClase >= fechaRecuperacion && n.FechaClase < fechaSiguiente)
            .ToListAsync();
        avisos.ForEach(n => n.Leida = true);

        _context.Actividades.Add(new Actividad
        {
            Tipo = "recuperacion",
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId,
            Fecha = DateTime.UtcNow,
            FechaClase = fechaRecuperacion
        });

        await _context.SaveChangesAsync();

        return Ok(new
        {
            recuperacion.Id,
            recuperacion.AlumnoId,
            recuperacion.TurnoId,
            recuperacion.Fecha,
            recuperacion.FechaRegistro,
            ClasesPendientesRecuperar = alumno.ClasesPendientesRecuperar
        });
    }

    // POST: api/Inscripciones/recuperacion/admin  (sin validación de taller)
    [HttpPost("recuperacion/admin")]
    public async Task<ActionResult<object>> InscribirRecuperacionAdmin(CreateRecuperacionDto dto)
    {
        var alumno = await _context.Alumnos.FindAsync(dto.AlumnoId);
        if (alumno == null)
            return NotFound("Alumno no encontrado.");

        // Volver a una clase propia cancelada ("des-cancelar") no pasa por la validación de recuperaciones.
        var desCancelacion = await TryDesCancelarAsync(alumno, dto);
        if (desCancelacion != null)
            return desCancelacion;

        if (alumno.ClasesPendientesRecuperar <= 0)
            return BadRequest("El alumno no tiene clases pendientes de recuperar.");

        var turno = await _context.Turnos
            .Include(t => t.Inscripciones.Where(i => i.Activa))
            .FirstOrDefaultAsync(t => t.Id == dto.TurnoId);

        if (turno == null || !turno.Activo)
            return BadRequest("El turno no existe o no está activo.");

        var fechaRecuperacion = DateTime.SpecifyKind(dto.Fecha.Date, DateTimeKind.Utc);
        var fechaSiguiente = fechaRecuperacion.AddDays(1);


        var yaExiste = await _context.RecuperacionesProgramadas
            .AnyAsync(r => r.AlumnoId == dto.AlumnoId && r.TurnoId == dto.TurnoId && r.Fecha == fechaRecuperacion);
        if (yaExiste)
            return BadRequest("El alumno ya tiene una recuperación programada para ese turno y fecha.");

        var inscripcionesActivas = turno.Inscripciones.Count;
        var ausenciasEnFecha = await _context.AusenciasProgramadas
            .Include(a => a.Inscripcion)
            .CountAsync(a => a.Inscripcion!.TurnoId == dto.TurnoId
                          && a.Inscripcion.Activa
                          && a.Fecha >= fechaRecuperacion && a.Fecha < fechaSiguiente);
        var recuperacionesEnFecha = await _context.RecuperacionesProgramadas
            .CountAsync(r => r.TurnoId == dto.TurnoId && r.Fecha >= fechaRecuperacion && r.Fecha < fechaSiguiente);

        var cuposDisponibles = turno.CuposMaximos - inscripcionesActivas + ausenciasEnFecha - recuperacionesEnFecha;
        if (cuposDisponibles <= 0)
            return BadRequest("No hay cupos disponibles para esa fecha.");

        var recuperacion = new RecuperacionProgramada
        {
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId,
            Fecha = fechaRecuperacion,
            FechaRegistro = DateTime.UtcNow
        };

        _context.RecuperacionesProgramadas.Add(recuperacion);
        alumno.ClasesPendientesRecuperar--;
        _context.Actividades.Add(new Actividad
        {
            Tipo = "recuperacion",
            AlumnoId = dto.AlumnoId,
            TurnoId = dto.TurnoId,
            Fecha = DateTime.UtcNow,
            FechaClase = fechaRecuperacion
        });

        await _context.SaveChangesAsync();

        return Ok(new
        {
            recuperacion.Id,
            recuperacion.AlumnoId,
            recuperacion.TurnoId,
            recuperacion.Fecha,
            recuperacion.FechaRegistro,
            ClasesPendientesRecuperar = alumno.ClasesPendientesRecuperar
        });
    }

    // GET: api/Inscripciones/alumno/5
    [HttpGet("alumno/{alumnoId}")]
    public async Task<ActionResult<IEnumerable<object>>> GetInscripcionesByAlumno(int alumnoId)
    {
        var inscripciones = await _context.Inscripciones
            .Include(i => i.Turno)
                .ThenInclude(t => t!.Taller)
            .Where(i => i.AlumnoId == alumnoId && i.Activa)
            .ToListAsync();

        var hoy = TimeHelper.HoyArgentina();
        var hasta = await GetHastaCancelacionAsync(hoy);

        // Cargar ausencias futuras de todas las inscripciones del alumno
        var inscripcionIds = inscripciones.Select(i => i.Id).ToList();
        var ausenciasPorInscripcion = await _context.AusenciasProgramadas
            .Where(a => inscripcionIds.Contains(a.InscripcionId) && a.Fecha >= hoy && a.Fecha < hasta)
            .GroupBy(a => a.InscripcionId)
            .ToDictionaryAsync(g => g.Key, g => g.Select(a => a.Fecha).ToList());

        var resultado = new List<object>();
        foreach (var i in inscripciones)
        {
            var turno = i.Turno;
            var proximasFechas = new List<DateTime>();
            if (turno != null)
            {
                // Sin tope fijo de cantidad: el límite lo da la ventana de meses
                proximasFechas = await GetProximasFechasClaseAsync(turno.Id, i.Id, hoy, 100);
            }
            var fechasCanceladas = ausenciasPorInscripcion.GetValueOrDefault(i.Id, new List<DateTime>());
            resultado.Add(new
            {
                i.Id,
                i.AlumnoId,
                i.TurnoId,
                i.FechaInscripcion,
                i.Activa,
                ProximasFechas = proximasFechas,
                FechasCanceladas = fechasCanceladas,
                Turno = turno != null ? new
                {
                    turno.Id,
                    turno.DiaSemana,
                    turno.HoraInicio,
                    turno.HoraFin,
                    turno.CuposMaximos,
                    turno.TallerId,
                    TallerNombre = turno.Taller != null ? turno.Taller.Nombre : null
                } : null
            });
        }

        return Ok(resultado);
    }

    // GET: api/Inscripciones/alumno/5/recuperaciones
    [HttpGet("alumno/{alumnoId}/recuperaciones")]
    public async Task<ActionResult<IEnumerable<object>>> GetRecuperacionesByAlumno(int alumnoId)
    {
        var hoy = TimeHelper.HoyArgentina();
        var recuperaciones = await _context.RecuperacionesProgramadas
            .Include(r => r.Turno)
                .ThenInclude(t => t!.Taller)
            .Where(r => r.AlumnoId == alumnoId && r.Fecha >= hoy)
            .OrderBy(r => r.Fecha)
            .Select(r => new
            {
                r.Id,
                r.AlumnoId,
                r.TurnoId,
                r.Fecha,
                Turno = r.Turno != null ? new
                {
                    r.Turno.Id,
                    r.Turno.DiaSemana,
                    r.Turno.HoraInicio,
                    r.Turno.HoraFin,
                    r.Turno.TallerId,
                    TallerNombre = r.Turno.Taller != null ? r.Turno.Taller.Nombre : null
                } : null
            })
            .ToListAsync();

        return Ok(recuperaciones);
    }

    // DELETE: api/Inscripciones/recuperacion/5
    [HttpDelete("recuperacion/{id}")]
    public async Task<IActionResult> CancelarRecuperacion(int id)
    {
        var recuperacion = await _context.RecuperacionesProgramadas
            .Include(r => r.Alumno)
            .Include(r => r.Turno)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (recuperacion == null)
            return NotFound("Recuperación no encontrada.");

        // Siempre se puede cancelar antes de que empiece la clase. La clase a recuperar
        // solo se devuelve si se cancela con la anticipación configurada.
        var ahora = TimeHelper.AhoraArgentina();
        var inicio = InicioClase(recuperacion.Fecha, recuperacion.Turno?.HoraInicio ?? TimeSpan.Zero);
        if (inicio <= ahora)
            return BadRequest("La clase ya comenzó, no se puede cancelar.");

        var horasAnticipacion = await GetHorasAnticipacionAsync();
        var devuelveRecuperacion = (inicio - ahora).TotalHours >= horasAnticipacion;

        _context.RecuperacionesProgramadas.Remove(recuperacion);

        if (devuelveRecuperacion && recuperacion.Alumno != null)
            recuperacion.Alumno.ClasesPendientesRecuperar++;

        _context.Actividades.Add(new Actividad
        {
            Tipo = "cancelacion_recuperacion",
            AlumnoId = recuperacion.AlumnoId,
            TurnoId = recuperacion.TurnoId,
            Fecha = DateTime.UtcNow,
            FechaClase = recuperacion.Fecha
        });

        await _context.SaveChangesAsync();

        await _lugarLiberado.NotificarSiCorrespondeAsync(recuperacion.TurnoId, recuperacion.Fecha, recuperacion.AlumnoId);

        return Ok(new
        {
            DevuelveRecuperacion = devuelveRecuperacion,
            HorasAnticipacion = horasAnticipacion,
            ClasesPendientesRecuperar = recuperacion.Alumno?.ClasesPendientesRecuperar ?? 0
        });
    }

    // POST: api/Inscripciones/cancelar-proximas
    [HttpPost("cancelar-proximas")]
    public async Task<ActionResult<object>> CancelarProximasClases(CancelarProximasDto dto)
    {
        if (dto.Cantidad < 1 || dto.Cantidad > 20)
            return BadRequest("Cantidad debe estar entre 1 y 20.");

        var inscripcion = await _context.Inscripciones
            .Include(i => i.Alumno)
            .Include(i => i.Turno)
            .FirstOrDefaultAsync(i => i.Id == dto.InscripcionId);
        if (inscripcion == null)
            return NotFound("Inscripción no encontrada.");
        if (!inscripcion.Activa)
            return BadRequest("La inscripción no está activa.");

        var hoy = TimeHelper.HoyArgentina();
        var ahora = TimeHelper.AhoraArgentina();
        var horaInicio = inscripcion.Turno?.HoraInicio ?? TimeSpan.Zero;

        List<DateTime> fechas;
        if (dto.Fecha.HasValue)
        {
            // Cancelar una fecha específica
            var fechaEspecifica = dto.Fecha.Value.Date;
            if (fechaEspecifica < hoy)
                return BadRequest("No se puede cancelar una fecha pasada.");
            if (InicioClase(fechaEspecifica, horaInicio) <= ahora)
                return BadRequest("La clase ya comenzó, no se puede cancelar.");

            var yaAusente = await _context.AusenciasProgramadas
                .AnyAsync(a => a.InscripcionId == inscripcion.Id && a.Fecha.Date == fechaEspecifica);
            if (yaAusente)
                return BadRequest("Esa fecha ya está cancelada.");

            fechas = new List<DateTime> { fechaEspecifica };
        }
        else
        {
            // Pedir una de más por si la de hoy ya empezó
            fechas = (await GetProximasFechasClaseAsync(inscripcion.TurnoId, inscripcion.Id, hoy, dto.Cantidad + 1))
                .Where(f => InicioClase(f, horaInicio) > ahora)
                .Take(dto.Cantidad)
                .ToList();
        }

        if (fechas.Count == 0)
            return BadRequest("No hay fechas de clase próximas para cancelar.");

        // Siempre se puede cancelar (el lugar se libera). La clase a recuperar solo se suma
        // si se cancela con al menos HorasAnticipacionCancelacion horas de anticipación.
        var horasAnticipacion = await GetHorasAnticipacionAsync();
        var conRecuperacion = 0;
        foreach (var fecha in fechas)
        {
            var generaRecuperacion = (InicioClase(fecha, horaInicio) - ahora).TotalHours >= horasAnticipacion;
            if (generaRecuperacion)
                conRecuperacion++;

            _context.AusenciasProgramadas.Add(new AusenciaProgramada
            {
                InscripcionId = inscripcion.Id,
                Fecha = DateTime.SpecifyKind(fecha, DateTimeKind.Utc),
                GeneraRecuperacion = generaRecuperacion
            });
        }

        if (inscripcion.Alumno != null)
            inscripcion.Alumno.ClasesPendientesRecuperar += conRecuperacion;

        foreach (var fechaCancelada in fechas)
        {
            _context.Actividades.Add(new Actividad
            {
                Tipo = "cancelacion",
                AlumnoId = inscripcion.AlumnoId,
                TurnoId = inscripcion.TurnoId,
                Fecha = DateTime.UtcNow,
                FechaClase = DateTime.SpecifyKind(fechaCancelada, DateTimeKind.Utc)
            });
        }

        await _context.SaveChangesAsync();

        foreach (var fechaCancelada in fechas)
            await _lugarLiberado.NotificarSiCorrespondeAsync(inscripcion.TurnoId, fechaCancelada, inscripcion.AlumnoId);

        return Ok(new
        {
            InscripcionId = inscripcion.Id,
            CantidadCancelada = fechas.Count,
            CantidadConRecuperacion = conRecuperacion,
            CantidadSinRecuperacion = fechas.Count - conRecuperacion,
            HorasAnticipacion = horasAnticipacion,
            Fechas = fechas,
            ClasesPendientesRecuperar = inscripcion.Alumno?.ClasesPendientesRecuperar ?? 0
        });
    }

    // GET: api/Inscripciones/turno/5
    [HttpGet("turno/{turnoId}")]
    public async Task<ActionResult<IEnumerable<object>>> GetInscripcionesByTurno(int turnoId)
    {
        var inscripciones = await _context.Inscripciones
            .Include(i => i.Alumno)
            .Where(i => i.TurnoId == turnoId && i.Activa)
            .Select(i => new
            {
                i.Id,
                i.AlumnoId,
                i.TurnoId,
                i.FechaInscripcion,
                i.Activa,
                Alumno = i.Alumno != null ? new
                {
                    i.Alumno.Id,
                    i.Alumno.Nombre,
                    i.Alumno.Apellido,
                    i.Alumno.Email,
                    i.Alumno.Telefono
                } : null
            })
            .ToListAsync();

        return Ok(inscripciones);
    }

    // GET: api/Inscripciones/turno/5/fecha/2026-02-12
    // Retorna alumnos regulares (sin ausencia) + alumnos de recuperación para esa fecha
    [HttpGet("turno/{turnoId}/fecha/{fecha}")]
    public async Task<ActionResult<IEnumerable<object>>> GetAlumnosPorTurnoYFecha(int turnoId, DateTime fecha)
    {
        var fechaDate = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
        var fechaSiguiente = fechaDate.AddDays(1);

        // Alumnos regulares inscriptos en el turno, excluyendo ausencias programadas para esa fecha
        var inscripcionesActivas = await _context.Inscripciones
            .Include(i => i.Alumno)
            .Where(i => i.TurnoId == turnoId && i.Activa && i.Alumno != null)
            .ToListAsync();

        var ausenciasEnFecha = await _context.AusenciasProgramadas
            .Where(a => a.Fecha >= fechaDate && a.Fecha < fechaSiguiente && a.Inscripcion!.TurnoId == turnoId)
            .Select(a => a.InscripcionId)
            .ToListAsync();
        var ausenciasSet = new HashSet<int>(ausenciasEnFecha);

        var alumnosRegulares = inscripcionesActivas
            .Where(i => !ausenciasSet.Contains(i.Id))
            .Select(i => new
            {
                i.Alumno!.Id,
                i.Alumno.Nombre,
                i.Alumno.Apellido,
                i.Alumno.Email,
                i.Alumno.Telefono,
                Tipo = "regular"
            })
            .ToList();

        var alumnosAusentes = inscripcionesActivas
            .Where(i => ausenciasSet.Contains(i.Id))
            .Select(i => new
            {
                i.Alumno!.Id,
                i.Alumno.Nombre,
                i.Alumno.Apellido,
                i.Alumno.Email,
                i.Alumno.Telefono,
                Tipo = "ausente"
            })
            .ToList();

        // Alumnos de recuperación para esa fecha y turno
        var alumnosRecuperacion = await _context.RecuperacionesProgramadas
            .Include(r => r.Alumno)
            .Where(r => r.TurnoId == turnoId && r.Fecha >= fechaDate && r.Fecha < fechaSiguiente && r.Alumno != null)
            .Select(r => new
            {
                r.Alumno!.Id,
                r.Alumno.Nombre,
                r.Alumno.Apellido,
                r.Alumno.Email,
                r.Alumno.Telefono,
                Tipo = "recuperacion"
            })
            .ToListAsync();

        var resultado = alumnosRegulares.Cast<object>().Concat(alumnosRecuperacion).Concat(alumnosAusentes).ToList();
        return Ok(resultado);
    }

    // GET: api/Inscripciones/actividades
    [HttpGet("actividades")]
    public async Task<ActionResult<IEnumerable<object>>> GetUltimasActividades([FromQuery] int limit = 10)
    {
        // Excluir asistencias e inasistencias del panel de administracion
        var tiposExcluidos = new[] { "asistencia", "inasistencia" };

        var actividades = await _context.Actividades
            .Include(a => a.Alumno)
            .Include(a => a.Turno)
            .Where(a => !tiposExcluidos.Contains(a.Tipo))
            .OrderByDescending(a => a.Fecha)
            .Take(limit)
            .Select(a => new
            {
                a.Id,
                a.Tipo,
                a.Fecha,
                a.FechaClase,
                Alumno = a.Alumno != null ? new
                {
                    a.Alumno.Id,
                    a.Alumno.Nombre,
                    a.Alumno.Apellido
                } : null,
                Turno = a.Turno != null ? new
                {
                    a.Turno.Id,
                    a.Turno.DiaSemana,
                    a.Turno.HoraInicio,
                    a.Turno.HoraFin
                } : null
            })
            .ToListAsync();

        return Ok(actividades);
    }

    // GET: api/Inscripciones/actividades/alumno/5
    [HttpGet("actividades/alumno/{alumnoId}")]
    public async Task<ActionResult<IEnumerable<object>>> GetActividadesByAlumno(
        int alumnoId,
        [FromQuery] int limit = 10,
        [FromQuery] string? tipo = null,
        [FromQuery] DateTime? fechaDesde = null,
        [FromQuery] DateTime? fechaHasta = null)
    {
        var query = _context.Actividades
            .Include(a => a.Turno)
            .Where(a => a.AlumnoId == alumnoId);

        // Filtro por tipo
        if (!string.IsNullOrEmpty(tipo))
        {
            query = query.Where(a => a.Tipo == tipo);
        }

        // Filtro por fecha desde
        if (fechaDesde.HasValue)
        {
            query = query.Where(a => a.Fecha >= fechaDesde.Value);
        }

        // Filtro por fecha hasta
        if (fechaHasta.HasValue)
        {
            var fechaHastaFin = fechaHasta.Value.Date.AddDays(1);
            query = query.Where(a => a.Fecha < fechaHastaFin);
        }

        var actividades = await query
            .OrderByDescending(a => a.Fecha)
            .Take(limit)
            .Select(a => new
            {
                a.Id,
                a.Tipo,
                a.Fecha,
                a.FechaClase,
                Turno = a.Turno != null ? new
                {
                    a.Turno.Id,
                    a.Turno.DiaSemana,
                    a.Turno.HoraInicio,
                    a.Turno.HoraFin
                } : null
            })
            .ToListAsync();

        return Ok(actividades);
    }
}
