// Vigencia de clases (turnos) e inscripciones: fechas opcionales desde/hasta, inclusivas.
// Las fechas llegan del backend como "2027-01-04T00:00:00Z" (medianoche UTC = día de calendario).

/** "2027-01-04T00:00:00Z" -> "2027-01-04" (o null) */
export const soloFecha = (valor) => (valor ? String(valor).slice(0, 10) : null);

/** ¿La clase (o inscripción) vale en esa fecha? fechaStr en formato "YYYY-MM-DD". */
export const vigenteEn = (item, fechaStr) => {
  if (!item) return false;
  const desde = soloFecha(item.fechaDesde);
  const hasta = soloFecha(item.fechaHasta);
  if (desde && fechaStr < desde) return false;
  if (hasta && fechaStr > hasta) return false;
  return true;
};

/** Fecha de hoy (hora local) en formato "YYYY-MM-DD". */
export const hoyStr = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
};

/** Primer día del mes siguiente, "YYYY-MM-DD". */
export const primeroDelMesSiguiente = () => {
  const d = new Date();
  const p = new Date(d.getFullYear(), d.getMonth() + 1, 1);
  return `${p.getFullYear()}-${String(p.getMonth() + 1).padStart(2, '0')}-01`;
};

/** "2027-01-04" -> "4/1/2027" */
export const formatoCorto = (valor) => {
  const f = soloFecha(valor);
  if (!f) return '';
  const [a, m, d] = f.split('-');
  return `${parseInt(d, 10)}/${parseInt(m, 10)}/${a}`;
};

/** Texto corto de vigencia: "desde 5/1/2027", "hasta 28/12/2026", "del ... al ..." o "" */
export const textoVigencia = (item) => {
  const desde = soloFecha(item?.fechaDesde);
  const hasta = soloFecha(item?.fechaHasta);
  if (desde && hasta) return `del ${formatoCorto(desde)} al ${formatoCorto(hasta)}`;
  if (desde) return `desde el ${formatoCorto(desde)}`;
  if (hasta) return `hasta el ${formatoCorto(hasta)}`;
  return '';
};
