namespace OlaCore.Models;

public class Turno
{
    public int Id { get; set; }
    public DayOfWeek DiaSemana { get; set; }
    public TimeSpan HoraInicio { get; set; }
    public TimeSpan HoraFin { get; set; }
    public int CuposMaximos { get; set; }
    public bool Activo { get; set; }
    
    // Relación con Profesor
    public int? ProfesorId { get; set; }
    public Profesor? Profesor { get; set; }

    // Relación con Taller
    public int? TallerId { get; set; }
    public Taller? Taller { get; set; }

    // Si true, las fechas de clase se toman de TurnoFechas en lugar de calcularse por DiaSemana
    public bool UsarFechasManuales { get; set; } = false;

    // Vigencia (opcional): primera y última fecha en que se dicta la clase.
    // Null = sin límite. Sirve para planificar meses por adelantado (ej. una clase que termina en diciembre).
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }

    // Cambio de cupo programado (opcional): desde CuposDesde (inclusive) el cupo pasa a ser CuposNuevos.
    // Antes de esa fecha sigue valiendo CuposMaximos.
    public int? CuposNuevos { get; set; }
    public DateTime? CuposDesde { get; set; }

    // Relaciones
    public ICollection<Inscripcion> Inscripciones { get; set; } = new List<Inscripcion>();
    public ICollection<Asistencia> Asistencias { get; set; } = new List<Asistencia>();
    public ICollection<TurnoFecha> FechasManuales { get; set; } = new List<TurnoFecha>();
}
