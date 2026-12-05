export function LevelBadge({ level }: { level: string }) {
  return <span className={`tf-chip tf-level-${level.toLowerCase()}`}>{level}</span>;
}
