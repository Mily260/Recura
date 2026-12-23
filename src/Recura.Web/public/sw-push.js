/* global self, clients */

function sanitizeSameOriginPath(rawUrl) {
  if (typeof rawUrl !== 'string' || rawUrl.length === 0) {
    return '/';
  }
  // Reject protocol-relative URLs (//evil.example) and absolute external origins.
  if (!rawUrl.startsWith('/') || rawUrl.startsWith('//')) {
    return '/';
  }
  try {
    const parsed = new URL(rawUrl, self.location.origin);
    if (parsed.origin !== self.location.origin) {
      return '/';
    }
    return `${parsed.pathname}${parsed.search}${parsed.hash}`;
  } catch {
    return '/';
  }
}

self.addEventListener('push', (event) => {
  let title = 'Recura';
  let body = 'Upcoming subscription reminder.';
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
      if (typeof payload.url === 'string') {
        url = sanitizeSameOriginPath(payload.url);
      }
      if (typeof payload.tag === 'string' && payload.tag.length > 0) {
        tag = payload.tag;
      }
    } catch {
      const text = event.data.text();
      if (text) {
        body = text;
      }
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
  const rawUrl =
    event.notification.data && typeof event.notification.data.url === 'string'
      ? event.notification.data.url
      : '/';
  const targetUrl = sanitizeSameOriginPath(rawUrl);

  event.waitUntil(
    clients.matchAll({ type: 'window', includeUncontrolled: true }).then(async (windowClients) => {
      for (const client of windowClients) {
        if ('focus' in client) {
          if ('navigate' in client && typeof client.navigate === 'function') {
            try {
              await client.navigate(targetUrl);
            } catch {
              // Ignore navigation failure and still focus the existing tab.
            }
          }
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
