// Copies what tsc doesn't emit into dist: the Tailwind source file a product imports.
import { copyFileSync } from "node:fs";

copyFileSync("src/tailwind.css", "dist/tailwind.css");
