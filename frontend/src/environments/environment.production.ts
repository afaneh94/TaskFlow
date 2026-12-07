export const environment = {
  production: true,
  // Same origin as the SPA: nginx (or the ingress) proxies /api and /hubs to the API, so the SameSite=Strict
  // refresh cookie and SignalR work without CORS.
  apiUrl: '/api/v1',
  hubUrl: '/hubs/board',
};
