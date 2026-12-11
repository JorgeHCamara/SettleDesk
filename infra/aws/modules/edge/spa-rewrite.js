// CloudFront Function (cloudfront-js-2.0), viewer request, default behaviour only.
// A path whose last segment has no dot is an Angular route: serve the app shell.
// Paths with a file extension (main-ABC123.js, favicon.ico) pass through unchanged.
function handler(event) {
  var request = event.request;
  var lastSegment = request.uri.substring(request.uri.lastIndexOf('/') + 1);
  if (lastSegment.indexOf('.') === -1) {
    request.uri = '/index.html';
  }
  return request;
}
