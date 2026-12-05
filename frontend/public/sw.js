// Service worker de Ola Taller: solo recibe notificaciones push (no cachea la app).

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (event) => event.waitUntil(self.clients.claim()));

self.addEventListener('push', (event) => {
  let data = {};
  try {
    data = event.data ? event.data.json() : {};
  } catch {
    data = { body: event.data ? event.data.text() : '' };
  }

  const title = data.title || 'Ola Taller';

  // Si el portal está abierto, que recargue los avisos sin esperar a que refresquen
  const avisarVentanas = self.clients.matchAll({ type: 'window', includeUncontrolled: true })
    .then((ventanas) => ventanas.forEach((v) => v.postMessage({ tipo: 'push', data })));

  event.waitUntil(Promise.all([avisarVentanas,
    self.registration.showNotification(title, {
      body: data.body || '',
      icon: '/icons/icon-192.png',
      badge: '/icons/icon-192.png',
      tag: data.tag || undefined,
      renotify: Boolean(data.tag),
      data: { url: data.url || '/' },
    }),
  ]));
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const url = new URL(event.notification.data?.url || '/', self.location.origin).href;

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((ventanas) => {
      // Si la app ya está abierta, la enfocamos y la llevamos a la página del aviso
      for (const ventana of ventanas) {
        if (ventana.url.startsWith(self.location.origin) && 'focus' in ventana) {
          ventana.navigate(url).catch(() => {});
          return ventana.focus();
        }
      }
      return self.clients.openWindow(url);
    })
  );
});
