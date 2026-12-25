export function createPrototype(options?: { dir?: string; base?: string; app?: string }): {
  target: string;
  port: number;
  app: string;
  base: string;
  warnings: string[];
};
export function main(argv: string[]): number;
