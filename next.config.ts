import type { NextConfig } from "next";
const nextConfig: NextConfig = {
  async rewrites() {
    const base = (process.env.DOTNET_BACKEND_URL || "http://127.0.0.1:5080").replace(/\/$/, "");
    return [{ source: "/gateway-api/:path*", destination: base + "/api/v1/:path*" }];
  },
};
export default nextConfig;
