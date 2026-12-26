export function AdminFieldError({ id, message }: { id?: string; message?: string | null }) {
  if (!message) return null;

  return (
    <p id={id} role="alert" className="text-sm text-destructive [overflow-wrap:anywhere]">
      {message}
    </p>
  );
}
