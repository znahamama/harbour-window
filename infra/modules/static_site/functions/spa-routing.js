// Single-page app routing for the site bucket. Attached to the default behaviour only: /v1/*, /docs
// and /openapi/* go to the API and never run it, so API 404s stay API 404s (a distribution-wide
// custom error response would turn them into index.html).
//
// A path whose last segment has no dot is an app route (/, /stations/holyrood-buoy-2) and is
// served /index.html, which the app routes in the browser. Files (/assets/index-x.js,
// /favicon.svg) pass through unchanged.
function handler(event) {
  var request = event.request;
  var uri = request.uri;
  var last = uri.substring(uri.lastIndexOf('/') + 1);
  if (last.indexOf('.') === -1) {
    request.uri = '/index.html';
  }
  return request;
}
