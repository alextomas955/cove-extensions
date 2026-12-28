import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";
import { uiTestOptions } from "./vite/createExtensionViteConfig";

export default defineConfig({ plugins: [react()], test: uiTestOptions });
