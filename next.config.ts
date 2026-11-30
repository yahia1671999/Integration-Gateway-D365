import type { NextConfig } from "next";
// Next.js is the UI only. All /api/v1 requests are reverse-proxied to ASP.NET Core.
// On Vercel set DOTNET_BACKEND_URL to the separately hosted HTTPS API origin.
const nextConfig: NextConfig = {
  async rewrites() {
    const base = (process.env.DOTNET_BACKEND_URL || "http://127.0.0.1:5080").replace(/\/$/, "");
    return { beforeFiles: [{ source: "/api/v1/:path*", destination: base + "/api/v1/:path*" }] };
  },
};
export default nextConfig;
