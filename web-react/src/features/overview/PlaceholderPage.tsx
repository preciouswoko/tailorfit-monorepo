import { RingTLoader } from '../../components/RingTLoader';

export function PlaceholderPage({ title, task }: { title: string; task: string }) {
  return (
    <div className="tf-state-card tf-placeholder">
      <RingTLoader size={52} />
      <p className="tf-side-label">Workspace in progress</p>
      <h2>{title}</h2>
      <p>Coming in {task}.</p>
    </div>
  );
}
