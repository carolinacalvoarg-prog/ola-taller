using System.Linq.Expressions;
using OlaCore.Models;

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
