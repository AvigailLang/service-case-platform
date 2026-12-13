import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Dev: Vite on :5173 proxies API + SignalR to ASP.NET Core on :5080.
// Build: output goes straight into the API's wwwroot, so one `dotnet run` serves everything.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5080',
      '/hubs': { target: 'http://localhost:5080', ws: true },
    },
  },
  build: {
    outDir: '../backend/ServiceDesk.Api/wwwroot',
    emptyOutDir: true,
  },
});
