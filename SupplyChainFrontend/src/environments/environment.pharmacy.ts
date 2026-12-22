// Single-computer installation (deploy/pharmacy): the API serves these screens itself, so everything is on the address the
// browser is already at. Build with: ng build --configuration production,pharmacy
export const environment = {
  production: true,
  apiUrl: `${window.location.origin}/api`,
  apiOrigin: window.location.origin
};
