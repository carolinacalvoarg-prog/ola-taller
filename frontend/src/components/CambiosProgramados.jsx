import { useEffect, useState } from 'react';
import { CalendarClock, AlertTriangle, Undo2, ArrowRight, X } from 'lucide-react';
import Card from './Card';
import { colors } from '../styles/colors';
import { inscripcionesService } from '../services/api';
import { formatoCorto, soloFecha, hoyStr } from '../utils/vigencia';

const dias = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'];

const nombreClase = (t) =>
  `${dias[t.diaSemana]} ${String(t.horaInicio).slice(0, 5)}${t.tallerNombre ? ` · ${t.tallerNombre}` : ''}`;

const filaStyle = {
  display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: '0.75rem',
  padding: '0.5rem 0.75rem', backgroundColor: colors.gray[50], borderRadius: '6px', fontSize: '0.875rem',
};

const botonChico = (color) => ({
  display: 'flex', alignItems: 'center', gap: '0.25rem', whiteSpace: 'nowrap',
  padding: '0.25rem 0.6rem', fontSize: '0.75rem', borderRadius: '6px', cursor: 'pointer',
  border: `1px solid ${color}`, color, backgroundColor: colors.white,
});

const tituloSeccion = { fontSize: '0.8rem', fontWeight: 600, color: colors.gray[600], margin: '0.75rem 0 0.375rem', textTransform: 'uppercase', letterSpacing: '0.03em' };

/**
 * Resumen de lo planificado de hoy en adelante: clases que empiezan o terminan,
 * alumnas que cambian de clase y cosas pendientes de resolver.
 */
function CambiosProgramados({ turnos, recargar, onAbrirClase, onCambio, showToast }) {
  const [datos, setDatos] = useState(null);

  const cargar = async () => {
    try {
      const res = await inscripcionesService.getCambiosProgramados();
      setDatos(res.data);
    } catch (error) {
      console.error('Error al cargar cambios programados:', error);
    }
  };

  useEffect(() => { cargar(); }, [recargar]);

  if (!datos) return null;
  const { clases = [], alumnos = [], alumnosSinMover = [], recuperacionesFueraDeVigencia = [] } = datos;
  if (clases.length + alumnos.length + alumnosSinMover.length + recuperacionesFueraDeVigencia.length === 0) return null;

  const hoy = hoyStr();

  const deshacer = async (inscripcionId) => {
    try {
      await inscripcionesService.deshacerCambio(inscripcionId);
      showToast('Cambio deshecho', 'success');
      onCambio();
    } catch (error) {
      showToast(typeof error.response?.data === 'string' ? error.response.data : 'No se pudo deshacer el cambio', 'error');
    }
  };

  const cancelarRecuperacion = async (recuperacionId) => {
    try {
      const res = await inscripcionesService.cancelarRecuperacion(recuperacionId);
      showToast(res.data?.devuelveRecuperacion ? 'Recuperación cancelada. Se le devolvió la clase.' : 'Recuperación cancelada', 'success');
      onCambio();
    } catch (error) {
      showToast(typeof error.response?.data === 'string' ? error.response.data : 'No se pudo cancelar la recuperación', 'error');
    }
  };

  // Una baja con clase nueva al día siguiente se deshace desde la clase nueva
  const tieneSiguiente = (a) => {
    const siguiente = new Date(soloFecha(a.fecha) + 'T12:00:00Z');
    siguiente.setUTCDate(siguiente.getUTCDate() + 1);
    const sig = siguiente.toISOString().slice(0, 10);
    return alumnos.some(o => o.tipo === 'empieza' && o.alumnoId === a.alumnoId && soloFecha(o.fecha) === sig);
  };

  const abrir = (turnoId) => {
    const turno = turnos.find(t => t.id === turnoId);
    if (turno) onAbrirClase(turno);
  };

  return (
    <Card style={{ borderLeft: `4px solid ${colors.primary}` }}>
      <div style={{ display: 'flex', alignItems: 'center', gap: '0.5rem', marginBottom: '0.25rem' }}>
        <CalendarClock size={20} style={{ color: colors.primary }} />
        <h3 style={{ fontSize: '1.05rem', fontWeight: 600, color: colors.gray[900] }}>Cambios programados</h3>
      </div>

      {(alumnosSinMover.length > 0 || recuperacionesFueraDeVigencia.length > 0) && (
        <>
          <div style={{ ...tituloSeccion, color: colors.warning, display: 'flex', alignItems: 'center', gap: '0.25rem' }}>
            <AlertTriangle size={14} /> Para resolver
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.375rem' }}>
            {alumnosSinMover.map(a => (
              <div key={`sm-${a.inscripcionId}`} style={filaStyle}>
                <span>
                  <strong>{a.alumnoNombre}</strong> sigue en {nombreClase(a.turno)}, que termina el {formatoCorto(a.turno.fechaHasta)}
                </span>
                <button style={botonChico(colors.primary)} onClick={() => abrir(a.turno.id)}>
                  <ArrowRight size={14} /> Mover
                </button>
              </div>
            ))}
            {recuperacionesFueraDeVigencia.map(r => (
              <div key={`rf-${r.recuperacionId}`} style={filaStyle}>
                <span>
                  <strong>{r.alumnoNombre}</strong> reservó recuperar el {formatoCorto(r.fecha)} en {nombreClase(r.turno)}, que no se dicta ese día
                </span>
                <button style={botonChico(colors.error)} onClick={() => cancelarRecuperacion(r.recuperacionId)}>
                  <X size={14} /> Cancelar
                </button>
              </div>
            ))}
          </div>
        </>
      )}

      {clases.length > 0 && (
        <>
          <div style={tituloSeccion}>Clases</div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.375rem' }}>
            {clases.map(t => {
              const empieza = soloFecha(t.fechaDesde) && soloFecha(t.fechaDesde) > hoy;
              const terminaPronto = soloFecha(t.fechaHasta) && soloFecha(t.fechaHasta) >= hoy;
              const cambiaCupo = t.cuposNuevos != null && soloFecha(t.cuposDesde) > hoy;
              if (cambiaCupo && !empieza && !terminaPronto) {
                return (
                  <div key={`c-${t.id}`} style={filaStyle}>
                    <span>
                      {nombreClase(t)}: el cupo pasa de {t.cuposMaximos} a <strong>{t.cuposNuevos}</strong> el <strong>{formatoCorto(t.cuposDesde)}</strong>
                    </span>
                  </div>
                );
              }
              return (
                <div key={`c-${t.id}`} style={filaStyle}>
                  <span>
                    {nombreClase(t)}: {empieza
                      ? <>empieza el <strong>{formatoCorto(t.fechaDesde)}</strong></>
                      : <>última clase el <strong>{formatoCorto(t.fechaHasta)}</strong></>}
                    {empieza && t.fechaHasta && <> y termina el {formatoCorto(t.fechaHasta)}</>}
                    {cambiaCupo && <>; el cupo pasa a {t.cuposNuevos} el {formatoCorto(t.cuposDesde)}</>}
                  </span>
                </div>
              );
            })}
          </div>
        </>
      )}

      {alumnos.length > 0 && (
        <>
          <div style={tituloSeccion}>Alumnas</div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: '0.375rem' }}>
            {alumnos.map(a => (
              <div key={`a-${a.inscripcionId}`} style={filaStyle}>
                <span>
                  <strong>{a.alumnoNombre}</strong>{' '}
                  {a.tipo === 'empieza'
                    ? <>empieza en {nombreClase(a.turno)} el {formatoCorto(a.fecha)}</>
                    : <>va a {nombreClase(a.turno)} hasta el {formatoCorto(a.fecha)}</>}
                </span>
                {(a.tipo === 'empieza' || !tieneSiguiente(a)) && (
                  <button style={botonChico(colors.gray[600])} onClick={() => deshacer(a.inscripcionId)} title="Anular este cambio">
                    <Undo2 size={14} /> Deshacer
                  </button>
                )}
              </div>
            ))}
          </div>
        </>
      )}
    </Card>
  );
}

export default CambiosProgramados;
