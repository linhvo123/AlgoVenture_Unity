export default {
  appType: "mpa",
  build: { outDir: process.env.ALGOVENTURE_WEB_OUTPUT || "_Builds/Web" },
  preview: {
    host: "127.0.0.1",
    port: 5175,
    strictPort: true,
    proxy: {
      "/api": {
        target: process.env.BACKEND_URL || `http://127.0.0.1:${process.env.PORT || 8081}`,
        changeOrigin: true,
      },
    },
  },
};
