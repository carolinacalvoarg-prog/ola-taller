import { useEffect, useState } from 'react';
import { BellRing, BellOff, Share, CheckCircle } from 'lucide-react';
import { colors } from '../styles/colors';
import { pushService } from '../services/api';
import { obtenerEstadoPush, activarPush, desactivarPush } from '../services/push';

const boton = (fondo, color = colors.white) => ({
  padding: '0.5rem 1rem',
  backgroundColor: fondo,
  color,
  border: fondo === 'transparent' ? `1px solid ${colors.gray[300]}` : 'none',
  borderRadius: '6px',
  cursor: 'pointer',
  fontSize: '0.8rem',
  fontWeight: '500',
});

/** Tarjeta del portal del alumno para activar las notificaciones push en este dispositivo. */
function ActivarAvisos({ alumnoId, onMensaje }) {
  const [estado, setEstado] = useState(null);
  const [trabajando, setTrabajando] = useState(false);
  const [ocultoIOS, setOcultoIOS] = useState(() => localStorage.getItem('ocultarAvisoInstalar') === '1');

  useEffect(() => {
    if (!alumnoId) return;
    obtenerEstadoPush(alumnoId).then(setEstado).catch(() => setEstado('no-soportado'));
  }, [alumnoId]);

  const ejecutar = async (accion, mensajeOk) => {
    try {
      setTrabajando(true);
      const nuevo = await accion();
      setEstado(nuevo);
      if (mensajeOk && nuevo !== 'bloqueado') onMensaje?.(mensajeOk(nuevo), 'success');
      if (nuevo === 'bloqueado') onMensaje?.('Bloqueaste las notificaciones. Podés habilitarlas desde la configuración del navegador.', 'error');
    } catch (error) {
      console.error('Error con las notificaciones:', error);
      onMensaje?.('No se pudieron activar las notificaciones en este dispositivo.', 'error');
    } finally {
      setTrabajando(false);
    }
  };

  if (!estado || estado === 'sin-configurar' || estado === 'no-soportado') return null;
  if (estado === 'instalar-ios' && ocultoIOS) return null;

  const contenedor = {
    display: 'flex',
    alignItems: 'center',
    gap: '0.75rem',
    flexWrap: 'wrap',
    padding: '0.875rem 1rem',
    marginBottom: '1.5rem',
    backgroundColor: colors.primary + '12',
    borderLeft: `4px solid ${colors.primary}`,
    borderRadius: '8px',
  };
  const titulo = { fontWeight: '600', color: colors.gray[900], fontSize: '0.9rem' };
  const texto = { color: colors.gray[600], fontSize: '0.85rem' };

  if (estado === 'activo') {
    return (
      <div style={{ ...contenedor, backgroundColor: colors.success + '12', borderLeft: `4px solid ${colors.success}` }}>
        <CheckCircle size={20} style={{ color: colors.success, flexShrink: 0 }} />
        <div style={{ flex: 1, minWidth: '200px' }}>
          <div style={titulo}>Avisos activados en este dispositivo</div>
          <div style={texto}>Te vamos a avisar cuando se libere un lugar para recuperar.</div>
        </div>
        <button
          style={boton('transparent', colors.gray[700])}
          disabled={trabajando}
          onClick={() => pushService.prueba(alumnoId)
            .then(() => onMensaje?.('Te mandamos una notificación de prueba.', 'success'))
            .catch(() => onMensaje?.('No se pudo mandar la prueba.', 'error'))}
        >
          Probar
        </button>
        <button
          style={boton('transparent', colors.gray[700])}
          disabled={trabajando}
          onClick={() => ejecutar(desactivarPush, () => 'Desactivaste los avisos en este dispositivo.')}
        >
          Desactivar
        </button>
      </div>
    );
  }

  if (estado === 'instalar-ios') {
    return (
      <div style={contenedor}>
        <Share size={20} style={{ color: colors.primary, flexShrink: 0 }} />
        <div style={{ flex: 1, minWidth: '200px' }}>
          <div style={titulo}>¿Querés recibir avisos en tu iPhone?</div>
          <div style={texto}>
            Tocá el botón Compartir y elegí &quot;Agregar a pantalla de inicio&quot;. Después abrí Ola Taller desde ese ícono y activá los avisos.
          </div>
        </div>
        <button
          style={boton('transparent', colors.gray[700])}
          onClick={() => { localStorage.setItem('ocultarAvisoInstalar', '1'); setOcultoIOS(true); }}
        >
          Ahora no
        </button>
      </div>
    );
  }

  if (estado === 'bloqueado') {
    return (
      <div style={{ ...contenedor, backgroundColor: colors.gray[100], borderLeft: `4px solid ${colors.gray[300]}` }}>
        <BellOff size={20} style={{ color: colors.gray[400], flexShrink: 0 }} />
        <div style={{ flex: 1, minWidth: '200px' }}>
          <div style={titulo}>Las notificaciones están bloqueadas</div>
          <div style={texto}>Para recibir avisos, habilitá las notificaciones de este sitio en la configuración del navegador.</div>
        </div>
      </div>
    );
  }

  // inactivo
  return (
    <div style={contenedor}>
      <BellRing size={20} style={{ color: colors.primary, flexShrink: 0 }} />
      <div style={{ flex: 1, minWidth: '200px' }}>
        <div style={titulo}>Recibí avisos en el celular</div>
        <div style={texto}>Te avisamos al instante cuando se libere un lugar para recuperar.</div>
      </div>
      <button
        style={{ ...boton(colors.primary), opacity: trabajando ? 0.7 : 1 }}
        disabled={trabajando}
        onClick={() => ejecutar(() => activarPush(alumnoId), () => '¡Listo! Vas a recibir avisos en este dispositivo.')}
      >
        {trabajando ? 'Activando...' : 'Activar avisos'}
      </button>
    </div>
  );
}

export default ActivarAvisos;
