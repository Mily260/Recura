/* global self, clients */

self.addEventListener('push', (event) => {
  let title = 'Recura';
  let body = 'You have an upcoming subscription notification.';
  let url = '/';
  let tag = 'recura-notification';

  if (event.data) {
    try {
      const payload = event.data.json();
      if (typeof payload.title === 'string' && payload.title.length > 0) {
        title = payload.title;
      }
      if (typeof payload.body === 'string' && payload.body.length > 0) {
        body = payload.body;
      }
      if (typeof payload.url === 'string' && payload.url.startsWith('/')) {
        url = payload.url;
      }
      if (typeof payload.tag === 'string' && payload.tag.length > 0) {
        tag = payload.tag;
      }
    } catch {
      body = event.data.text();
    }
  }

  event.waitUntil(
    self.registration.showNotification(title, {
      body,
      icon: '/pwa-192x192.png',
      badge: '/favicon-64x64.png',
      tag,
      data: { url },
    }),
  );
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const targetUrl =
    event.notification.data && typeof event.notification.data.url === 'string'
      ? event.notification.data.url
      : '/';

  event.waitUntil(
    clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windowClients) => {
      for (const client of windowClients) {
        if ('focus' in client) {
          return client.focus();
        }
      }
      if (clients.openWindow) {
        return clients.openWindow(targetUrl);
      }
      return undefined;
    }),
  );
});
