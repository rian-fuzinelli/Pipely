import type { NextConfig } from "next";

// The browser only talks to this origin. /api and /hubs are proxied to the Pipely API,
// so the API's SameSite=Strict auth cookie works without CORS.
const apiUrl = process.env.PIPELY_API_URL ?? "http://localhost:5160";

// The home page alone, as static files under /pipely for GitHub Pages (see the "site" job in CI).
const siteConfig: NextConfig = { output: "export", basePath: "/pipely", trailingSlash: true };

const appConfig: NextConfig = {
  output: "standalone",
  // Compression buffers the proxied SignalR event stream (SSE).
  compress: false,
  async rewrites() {
    return [
      { source: "/api/:path*", destination: `${apiUrl}/api/:path*` },
      { source: "/hubs/:path*", destination: `${apiUrl}/hubs/:path*` },
      // Incoming webhook triggers: the API port is local-only, so the UI's port is the public entry point.
      { source: "/hooks/:path*", destination: `${apiUrl}/hooks/:path*` },
    ];
  },
};

export default process.env.NEXT_PUBLIC_PIPELY_SITE === "1" ? siteConfig : appConfig;
