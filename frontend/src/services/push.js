import { pushService } from './api';

// Ayudas para las notificaciones push del portal del alumno.

export const esIOS = () =>
  /iPad|iPhone|iPod/.test(navigator.userAgent) ||
  (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);

// true si la app se abrió desde el ícono de la pantalla de inicio
export const esAppInstalada = () =>
  window.matchMedia?.('(display-mode: standalone)').matches || window.navigator.standalone === true;

export const pushSoportado = () =>
  'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;

export const registrarServiceWorker = () => {
  if (!('serviceWorker' in navigator)) return;
  window.addEventListener('load', () => {
    navigator.serviceWorker.register('/sw.js').catch((err) => console.error('No se pudo registrar el service worker:', err));
  });
};

// La clave VAPID viene en base64url y PushManager la quiere como bytes
const base64UrlABytes = (base64) => {
  const relleno = '='.repeat((4 - (base64.length % 4)) % 4);
  const b64 = (base64 + relleno).replace(/-/g, '+').replace(/_/g, '/');
  const bin = window.atob(b64);
  return Uint8Array.from(bin, (c) => c.charCodeAt(0));
};

const obtenerSuscripcionActual = async () => {
  if (!pushSoportado()) return null;
  const registro = await navigator.serviceWorker.getRegistration();
  return registro ? registro.pushManager.getSubscription() : null;
};

/**
 * Estado de los avisos en este dispositivo:
 * 'sin-configurar' (el servidor no tiene claves), 'instalar-ios' (iPhone sin agregar a inicio),
 * 'no-soportado', 'bloqueado', 'activo', 'inactivo'.
 */
export const obtenerEstadoPush = async (alumnoId) => {
  if (!pushSoportado()) {
    return esIOS() && !esAppInstalada() ? 'instalar-ios' : 'no-soportado';
  }

  try {
    await pushService.getClavePublica();
  } catch {
    return 'sin-configurar';
  }

  if (Notification.permission === 'denied') return 'bloqueado';

  const suscripcion = await obtenerSuscripcionActual();
  if (suscripcion && Notification.permission === 'granted') {
    // Volvemos a mandarla por si el servidor la perdió o el dispositivo cambió de alumno
    pushService.suscribir(alumnoId, suscripcion.toJSON()).catch(() => {});
    return 'activo';
  }
  return 'inactivo';
};

/** Pide permiso y suscribe este dispositivo. Devuelve el nuevo estado. */
export const activarPush = async (alumnoId) => {
  const permiso = await Notification.requestPermission();
  if (permiso !== 'granted') return permiso === 'denied' ? 'bloqueado' : 'inactivo';

  const { data } = await pushService.getClavePublica();
  const registro = await navigator.serviceWorker.register('/sw.js');
  await navigator.serviceWorker.ready;

  let suscripcion = await registro.pushManager.getSubscription();
  if (!suscripcion) {
    suscripcion = await registro.pushManager.subscribe({
      userVisibleOnly: true,
      applicationServerKey: base64UrlABytes(data.clavePublica),
    });
  }

  await pushService.suscribir(alumnoId, suscripcion.toJSON());
  return 'activo';
};

/** Da de baja los avisos en este dispositivo (también se usa al cerrar sesión). */
export const desactivarPush = async () => {
  const suscripcion = await obtenerSuscripcionActual();
  if (!suscripcion) return 'inactivo';
  const endpoint = suscripcion.endpoint;
  await suscripcion.unsubscribe().catch(() => {});
  await pushService.desuscribir(endpoint).catch(() => {});
  return 'inactivo';
};
