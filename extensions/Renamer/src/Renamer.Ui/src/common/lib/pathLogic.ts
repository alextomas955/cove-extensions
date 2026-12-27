/** Last path segment, tolerant of both `/` and `\` separators (Windows paths). */
export function basename(p: string): string {
  return p.slice(Math.max(p.lastIndexOf("/"), p.lastIndexOf("\\")) + 1);
}
