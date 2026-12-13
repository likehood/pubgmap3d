import { defineConfig } from 'vite';
// base './' : dist 를 어느 경로에 올려도(사내 서버 하위 경로, 로컬 파일 서버) 그대로 돈다
export default defineConfig({ base: './', build: { chunkSizeWarningLimit: 1200 } });
