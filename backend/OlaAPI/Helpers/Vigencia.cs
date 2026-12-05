using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using OlaCore.Models;
using OlaInfrastructure.Data;

namespace OlaAPI.Helpers;

/// <summary>
/// Reglas de vigencia de clases (Turno) e inscripciones. Las fechas se guardan como medianoche UTC
/// (igual que el resto de las fechas de clase) y los límites son inclusivos. Null = sin límite.
/// </summary>
public static class Vigencia
{
    public static DateTime Dia(DateTime fecha) => DateTime.SpecifyKind(fecha.Date, DateTimeKind.Utc);

    public static DateTime? Dia(DateTime? fecha) => fecha.HasValue ? Dia(fecha.Value) : null;

    /// <summary>¿La clase se dicta en esa fecha según su vigencia? (no mira día de semana ni días sin clase)</summary>
    public static bool TurnoVigente(Turno turno, DateTime fecha)
    {
        var dia = fecha.Date;
        return (turno.FechaDesde == null || dia >= turno.FechaDesde.Value.Date)
            && (turno.FechaHasta == null || dia <= turno.FechaHasta.Value.Date);
    }

    /// <summary>¿El alumno va a esta clase en esa fecha?</summary>
    public static bool InscripcionVigente(Inscripcion inscripcion, DateTime fecha)
    {
        var dia = fecha.Date;
        return inscripcion.Activa
            && (inscripcion.FechaDesde == null || dia >= inscripcion.FechaDesde.Value.Date)
            && (inscripcion.FechaHasta == null || dia <= inscripcion.FechaHasta.Value.Date);
    }

    /// <summary>Cupo de la clase en esa fecha, teniendo en cuenta un cambio de cupo programado.</summary>
    public static int CuposEn(Turno turno, DateTime fecha) =>
        turno.CuposNuevos.HasValue && turno.CuposDesde.HasValue && fecha.Date >= turno.CuposDesde.Value.Date
            ? turno.CuposNuevos.Value
            : turno.CuposMaximos;

    /// <summary>
    /// ¿Entra un alumno más como fijo en la clase desde esa fecha en adelante? Revisa fecha por fecha
    /// (cada vez que empieza otra inscripción o cambia el cupo), así un cambio programado para enero
    /// no queda bloqueado por el cupo de diciembre.
    /// </summary>
    public static async Task<bool> HayLugarDesdeAsync(OlaDbContext context, Turno turno, DateTime desde)
    {
        var dia = Dia(desde);
        var inscripciones = await context.Inscripciones
            .Where(InscripcionVigenteDesde(dia))
            .Where(i => i.TurnoId == turno.Id)
            .Select(i => new { i.FechaDesde, i.FechaHasta })
            .ToListAsync();

        var puntos = new List<DateTime> { dia.Date };
        puntos.AddRange(inscripciones
            .Where(i => i.FechaDesde.HasValue && i.FechaDesde.Value.Date > dia.Date)
            .Select(i => i.FechaDesde!.Value.Date));
        if (turno.CuposDesde.HasValue && turno.CuposDesde.Value.Date > dia.Date)
            puntos.Add(turno.CuposDesde.Value.Date);

        foreach (var p in puntos.Distinct())
        {
            if (turno.FechaHasta.HasValue && p > turno.FechaHasta.Value.Date) continue;
            var inscriptos = inscripciones.Count(i =>
                (i.FechaDesde == null || i.FechaDesde.Value.Date <= p)
                && (i.FechaHasta == null || i.FechaHasta.Value.Date >= p));
            if (inscriptos + 1 > CuposEn(turno, p))
                return false;
        }
        return true;
    }

    /// <summary>Filtro para consultas EF: inscripciones activas que valen en ese día.</summary>
    public static Expression<Func<Inscripcion, bool>> InscripcionVigenteEn(DateTime fecha)
    {
        var dia = Dia(fecha);
        return i => i.Activa
            && (i.FechaDesde == null || i.FechaDesde <= dia)
            && (i.FechaHasta == null || i.FechaHasta >= dia);
    }

    /// <summary>Filtro para consultas EF: inscripciones activas que valen en algún día desde esa fecha en adelante.</summary>
    public static Expression<Func<Inscripcion, bool>> InscripcionVigenteDesde(DateTime fecha)
    {
        var dia = Dia(fecha);
        return i => i.Activa && (i.FechaHasta == null || i.FechaHasta >= dia);
    }
}
