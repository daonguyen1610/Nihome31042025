import { useNavigate, useOutletContext } from "react-router-dom";

/** What a list page hands to the form dialog it shows through its `<Outlet />`. */
export interface FormDialogContext {
  /** Reload the list after the form saved. */
  onSaved: () => void;
}

/** Route and reload helpers for a form dialog that sits over its list page. */
export function useFormDialog(listPath: string) {
  const navigate = useNavigate();
  const context = useOutletContext<FormDialogContext | null>();
  return {
    close: () => navigate(listPath),
    saved: () => {
      context?.onSaved();
      navigate(listPath);
    },
  };
}
