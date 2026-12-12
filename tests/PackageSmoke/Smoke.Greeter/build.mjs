// Stands in for a frontend build: writes its output to wwwroot, where the plug-in SDK picks it up.
import { writeFileSync } from "node:fs";

writeFileSync("wwwroot/gen.js", "export const generated = true;\n");
