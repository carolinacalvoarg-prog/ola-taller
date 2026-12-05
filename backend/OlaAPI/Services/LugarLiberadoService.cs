using System.Net;
using Microsoft.EntityFrameworkCore;
using OlaAPI.Helpers;
using OlaCore.Models;
using OlaInfrastructure.Data;

namespace OlaAPI.Services;

/// <summary>
/// Avisa a los alumnos con clases para recuperar cuando se libera un lugar
/// en una clase que estaba completa. Crea un aviso en el portal y encola un email.
/// </summary>
public class LugarLiberadoService
{
    public const string TipoLugarLiberado = "lugar_liberado";
    public const string ClaveConfigEmail = "AvisoLugarLiberadoEmail"; // "false" apaga los emails (el aviso en el portal sigue)

    private static readonly string[] Dias = { "domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado" };

    private readonly OlaDbContext _context;
    private readonly EmailQueue _emailQueue;
    private readonly PushQueue _pushQueue;
    private readonly ILogger<LugarLiberadoService> _logger;

    public LugarLiberadoService(OlaDbContext context, EmailQueue emailQueue, PushQueue pushQueue, ILogger<LugarLiberadoService> logger)
    {
        _context = context;
        _emailQueue = emailQueue;
        _pushQueue = pushQueue;
        _logger = logger;
    }

    /// <summary>Cupos libres de un turno en una fecha puntual (misma fórmula que el resto de la API).</summary>
    public static async Task<int> CuposDisponiblesAsync(OlaDbContext context, Turno turno, DateTime fecha)
    {
        var dia = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);
        var diaSiguiente = dia.AddDays(1);

        var inscripcionesActivas = await context.Inscripciones
            .Where(Vigencia.InscripcionVigenteEn(dia))
            .CountAsync(i => i.TurnoId == turno.Id);
        var ausencias = await context.AusenciasProgramadas
            .CountAsync(a => a.Inscripcion!.TurnoId == turno.Id && a.Inscripcion.Activa
                          && a.Fecha >= dia && a.Fecha < diaSiguiente);
        var recuperaciones = await context.RecuperacionesProgramadas
            .CountAsync(r => r.TurnoId == turno.Id && r.Fecha >= dia && r.Fecha < diaSiguiente);

        return Vigencia.CuposEn(turno, dia) - inscripcionesActivas + ausencias - recuperaciones;
    }

    /// <summary>
    /// Llamar DESPUÉS de guardar el cambio que liberó el lugar. Nunca tira excepción:
    /// si algo falla, se loguea y la cancelación del alumno sigue siendo válida.
    /// </summary>
    public async Task NotificarSiCorrespondeAsync(int turnoId, DateTime fechaClase, int? alumnoQueLibera)
    {
        try
        {
            await NotificarAsync(turnoId, fechaClase, alumnoQueLibera);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error avisando lugar liberado (turno {TurnoId}, {Fecha:yyyy-MM-dd})", turnoId, fechaClase);
        }
    }

    private async Task NotificarAsync(int turnoId, DateTime fechaClase, int? alumnoQueLibera)
    {
        var fecha = DateTime.SpecifyKind(fechaClase.Date, DateTimeKind.Utc);
        var turno = await _context.Turnos.Include(t => t.Taller).FirstOrDefaultAsync(t => t.Id == turnoId);
        if (turno == null || !turno.Activo) return;
        if (!Vigencia.TurnoVigente(turno, fecha)) return;

        // Solo clases que todavía no empezaron
        var ahora = TimeHelper.AhoraArgentina();
        var hoy = TimeHelper.HoyArgentina();
        if (fecha < hoy || (fecha == hoy && ahora.TimeOfDay >= turno.HoraInicio)) return;

        if (await _context.DiasSinClase.AnyAsync(d => d.Fecha >= fecha && d.Fecha < fecha.AddDays(1))) return;

        // Solo avisamos cuando la clase estaba completa y quedó exactamente 1 lugar.
        // Si ya había lugares, los alumnos ya podían verlos en el portal.
        var cupos = await CuposDisponiblesAsync(_context, turno, fecha);
        if (cupos != 1) return;

        var candidatos = await BuscarAlumnosInteresadosAsync(turno, fecha);
        if (alumnoQueLibera.HasValue) candidatos.RemoveAll(a => a.Id == alumnoQueLibera.Value);

        // No repetir el aviso para la misma clase
        var yaAvisados = await _context.Notificaciones
            .Where(n => n.Tipo == TipoLugarLiberado && n.TurnoId == turnoId
                     && n.FechaClase >= fecha && n.FechaClase < fecha.AddDays(1))
            .Select(n => n.AlumnoId)
            .ToListAsync();
        var yaAvisadosSet = yaAvisados.ToHashSet();
        candidatos = candidatos.Where(a => !yaAvisadosSet.Contains(a.Id)).ToList();
        if (candidatos.Count == 0) return;

        var descripcionClase = DescribirClase(turno, fecha);
        var notificaciones = candidatos.Select(a => new Notificacion
        {
            AlumnoId = a.Id,
            Tipo = TipoLugarLiberado,
            TurnoId = turno.Id,
            FechaClase = fecha,
            Mensaje = $"Se liberó un lugar el {descripcionClase}. Si te sirve para recuperar, reservalo desde tu portal.",
            FechaCreacion = DateTime.UtcNow,
            Leida = false
        }).ToList();

        _context.Notificaciones.AddRange(notificaciones);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Lugar liberado: {Cantidad} aviso(s) para turno {TurnoId} {Fecha:yyyy-MM-dd}", notificaciones.Count, turno.Id, fecha);

        // Push a los celulares que activaron las notificaciones (no depende del switch de email)
        foreach (var n in notificaciones)
            _pushQueue.Encolar(new PushPendiente(
                n.AlumnoId,
                "Se liberó un lugar",
                $"{Capitalizar(descripcionClase)}. Reservalo desde tu portal si te sirve para recuperar.",
                "/portal-alumno",
                $"lugar-{turno.Id}-{fecha:yyyyMMdd}"));

        if (!await EmailHabilitadoAsync()) return;

        var portalUrl = (Environment.GetEnvironmentVariable("FRONTEND_URL") ?? "https://ola-taller.vercel.app").TrimEnd('/');
        var alumnosPorId = candidatos.ToDictionary(a => a.Id);
        foreach (var n in notificaciones)
        {
            var alumno = alumnosPorId[n.AlumnoId];
            if (string.IsNullOrWhiteSpace(alumno.Email)) continue;
            _emailQueue.Encolar(new EmailPendiente(
                alumno.Email,
                $"Se liberó un lugar: {Capitalizar(descripcionClase)}",
                ArmarHtml(alumno.Nombre, descripcionClase, portalUrl),
                n.Id));
        }
    }

    /// <summary>
    /// Alumnos activos con clases para recuperar, que pueden recuperar en el taller del turno
    /// y que todavía no están anotados en esa clase.
    /// </summary>
    private async Task<List<Alumno>> BuscarAlumnosInteresadosAsync(Turno turno, DateTime fecha)
    {
        var query = _context.Alumnos.Where(a => a.Activo && a.ClasesPendientesRecuperar > 0);

        if (turno.TallerId.HasValue)
        {
            // Mismo criterio que InscribirRecuperacion: su propio taller + talleres con permiso cruzado
            var grupoTallerIds = await _context.TalleresRecuperacionPermitida
                .Where(p => p.TallerPermitidoId == turno.TallerId.Value)
                .Select(p => p.TallerId)
                .ToListAsync();
            grupoTallerIds.Add(turno.TallerId.Value);

            query = query.Where(a => _context.Inscripciones.Any(i =>
                i.AlumnoId == a.Id && i.Activa
                && i.Turno!.TallerId.HasValue && grupoTallerIds.Contains(i.Turno.TallerId!.Value)));
        }

        var alumnos = await query.ToListAsync();

        var diaSiguiente = fecha.AddDays(1);
        var inscriptosEnTurno = await _context.Inscripciones
            .Where(Vigencia.InscripcionVigenteEn(fecha))
            .Where(i => i.TurnoId == turno.Id)
            .Select(i => i.AlumnoId)
            .ToListAsync();
        var recuperandoEseDia = await _context.RecuperacionesProgramadas
            .Where(r => r.TurnoId == turno.Id && r.Fecha >= fecha && r.Fecha < diaSiguiente)
            .Select(r => r.AlumnoId)
            .ToListAsync();
        var excluir = inscriptosEnTurno.Concat(recuperandoEseDia).ToHashSet();

        return alumnos.Where(a => !excluir.Contains(a.Id)).ToList();
    }

    private async Task<bool> EmailHabilitadoAsync()
    {
        var valor = await _context.ConfiguracionesSistema
            .Where(c => c.Clave == ClaveConfigEmail)
            .Select(c => c.Valor)
            .FirstOrDefaultAsync();
        return !string.Equals(valor?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
    }

    public static string DescribirClase(Turno turno, DateTime fecha)
    {
        var hora = $"{turno.HoraInicio.Hours:D2}:{turno.HoraInicio.Minutes:D2}";
        var taller = turno.Taller != null ? $" ({turno.Taller.Nombre})" : "";
        return $"{Dias[(int)fecha.DayOfWeek]} {fecha:dd/MM} a las {hora}{taller}";
    }

    private static string Capitalizar(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s[1..];

    private static string ArmarHtml(string nombre, string descripcionClase, string portalUrl)
    {
        var n = WebUtility.HtmlEncode(nombre);
        var c = WebUtility.HtmlEncode(descripcionClase);
        var url = WebUtility.HtmlEncode(portalUrl);
        return $@"<div style=""font-family:Arial,sans-serif;max-width:480px;margin:auto;color:#333"">
  <h2 style=""color:#B67B5F"">¡Se liberó un lugar!</h2>
  <p>Hola {n},</p>
  <p>Se liberó un lugar el <strong>{c}</strong>.</p>
  <p>Como tenés clases para recuperar, te avisamos por si te sirve. El lugar es para quien lo reserve primero.</p>
  <p style=""margin:24px 0""><a href=""{url}"" style=""background:#B67B5F;color:#fff;padding:12px 20px;border-radius:6px;text-decoration:none"">Reservar en Ola Taller</a></p>
  <p style=""font-size:12px;color:#888"">Recibís este aviso porque tenés clases pendientes de recuperar.</p>
</div>";
    }
}
