import axios from 'axios';

const API_BASE_URL = import.meta.env.VITE_API_URL || 'http://localhost:5001/api';

const api = axios.create({
  baseURL: API_BASE_URL,
  headers: {
    'Content-Type': 'application/json',
    'Cache-Control': 'no-cache',
  },
});

// Servicios de Alumnos
export const alumnosService = {
  getAll: () => api.get('/alumnos'),
  getById: (id) => api.get(`/alumnos/${id}`),
  create: (alumno) => api.post('/alumnos', alumno),
  update: (id, alumno) => api.put(`/alumnos/${id}`, alumno),
  delete: (id) => api.delete(`/alumnos/${id}`),
};

// Servicios de Turnos
export const turnosService = {
  getAll: () => api.get('/turnos'),
  getAllConFechas: () => api.get('/turnos?incluirFechas=true'),
  getById: (id) => api.get(`/turnos/${id}`),
  getByProfesor: (profesorId) => api.get(`/turnos/profesor/${profesorId}`),
  create: (turno) => api.post('/turnos', turno),
  update: (id, turno) => api.put(`/turnos/${id}`, turno),
  delete: (id) => api.delete(`/turnos/${id}`),
  getFechasManuales: (turnoId) => api.get(`/turnos/${turnoId}/fechas`),
  addFechaManual: (turnoId, fecha) => api.post(`/turnos/${turnoId}/fechas`, { fecha }),
  deleteFechaManual: (turnoId, fechaId) => api.delete(`/turnos/${turnoId}/fechas/${fechaId}`),
};

// Servicios de Talleres
export const talleresService = {
  getAll: () => api.get('/talleres'),
  create: (taller) => api.post('/talleres', taller),
  update: (id, taller) => api.put(`/talleres/${id}`, taller),
  delete: (id) => api.delete(`/talleres/${id}`),
  addRecuperacionPermitida: (tallerId, tallerPermitidoId) =>
    api.post(`/talleres/${tallerId}/recuperaciones`, { tallerPermitidoId }),
  deleteRecuperacionPermitida: (tallerId, tallerPermitidoId) =>
    api.delete(`/talleres/${tallerId}/recuperaciones/${tallerPermitidoId}`),
};

// Servicios de Inscripciones
export const inscripcionesService = {
  create: (inscripcion) => api.post('/inscripciones', inscripcion),
  getByAlumno: (alumnoId) => api.get(`/inscripciones/alumno/${alumnoId}`),
  getByTurno: (turnoId) => api.get(`/inscripciones/turno/${turnoId}`),
  getAlumnosPorTurnoYFecha: (turnoId, fecha) => api.get(`/inscripciones/turno/${turnoId}/fecha/${fecha}`),
  cancelar: (id) => api.delete(`/inscripciones/${id}`),
  programarCambio: (id, { fechaDesde, turnoNuevoId = null }) =>
    api.post(`/inscripciones/${id}/programar-cambio`, { fechaDesde, turnoNuevoId }),
  deshacerCambio: (id) => api.delete(`/inscripciones/${id}/cambio-programado`),
  getCambiosProgramados: () => api.get('/inscripciones/cambios-programados'),
  cancelarProximas: (inscripcionId, cantidad, fecha) => api.post('/inscripciones/cancelar-proximas', { inscripcionId, cantidad, ...(fecha && { fecha }) }),
  inscribirRecuperacion: (inscripcion) => api.post('/inscripciones/recuperacion', inscripcion),
  inscribirRecuperacionAdmin: (inscripcion) => api.post('/inscripciones/recuperacion/admin', inscripcion),
  getRecuperacionesByAlumno: (alumnoId) => api.get(`/inscripciones/alumno/${alumnoId}/recuperaciones`),
  cancelarRecuperacion: (id) => api.delete(`/inscripciones/recuperacion/${id}`),
  getActividades: (limit = 10) => api.get(`/inscripciones/actividades?limit=${limit}`),
  getActividadesByAlumno: (alumnoId, { limit = 10, tipo = '', fechaDesde = '', fechaHasta = '' } = {}) => {
    let url = `/inscripciones/actividades/alumno/${alumnoId}?limit=${limit}`;
    if (tipo) url += `&tipo=${tipo}`;
    if (fechaDesde) url += `&fechaDesde=${fechaDesde}`;
    if (fechaHasta) url += `&fechaHasta=${fechaHasta}`;
    return api.get(url);
  },
};

// Servicios de Asistencias
export const asistenciasService = {
  create: (asistencia) => api.post('/asistencias', asistencia),
  marcarMultiple: (asistencias) => api.post('/asistencias/marcar-multiple', asistencias),
  getByTurnoYFecha: (turnoId, fecha) => api.get(`/asistencias/turno/${turnoId}?fecha=${fecha}`),
  getByAlumno: (alumnoId) => api.get(`/asistencias/alumno/${alumnoId}`),
  getReporte: (alumnoId) => api.get(`/asistencias/reporte/alumno/${alumnoId}`),
  getHistorialByTurno: (turnoId) => api.get(`/asistencias/historial/turno/${turnoId}`),
};

// Servicios de Autenticacion
export const authService = {
  login: (email, password) => api.post('/auth/login', { email, password }),
  changePassword: (id, newPassword) => api.put(`/auth/change-password/${id}`, { newPassword }),
  getUsuarios: () => api.get('/auth/usuarios'),
};

// Servicios de Configuracion
export const configuracionService = {
  getAll: () => api.get('/configuracion'),
  get: (clave) => api.get(`/configuracion/${clave}`),
  update: (clave, valor) => api.put(`/configuracion/${clave}`, { valor }),
};

// Servicios de Días sin clase (feriados, etc.)
export const diasSinClaseService = {
  getByMes: (anio, mes) => api.get(`/diassinclase?anio=${anio}&mes=${mes}`),
  create: (dia) => api.post('/diassinclase', dia),
  delete: (id) => api.delete(`/diassinclase/${id}`),
};

// Servicios de Notificaciones (avisos en el portal del alumno)
export const notificacionesService = {
  getByAlumno: (alumnoId) => api.get(`/notificaciones/alumno/${alumnoId}`),
  marcarLeida: (id) => api.post(`/notificaciones/${id}/leida`),
};

// Notificaciones push (celular / navegador)
export const pushService = {
  getClavePublica: () => api.get('/push/clave-publica'),
  suscribir: (alumnoId, suscripcion) => api.post('/push/suscribir', { alumnoId, ...suscripcion }),
  desuscribir: (endpoint) => api.post('/push/desuscribir', { endpoint }),
  prueba: (alumnoId) => api.post(`/push/prueba/${alumnoId}`),
};

export default api;
