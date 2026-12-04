import { useCallback } from "react";
import { useSearchParams } from "react-router-dom";

/**
 * One choice from a fixed list, such as the open tab, kept in the address so Back and refresh
 * return to it. The first value is the default and leaves the address clean.
 */
export function useUrlChoice<T extends string>(name: string, values: readonly T[]) {
  const [searchParams, setSearchParams] = useSearchParams();
  const raw = searchParams.get(name) as T | null;
  const value = raw && values.includes(raw) ? raw : values[0];
  const fallback = values[0];
  const setValue = useCallback(
    (next: T) =>
      setSearchParams(
        (prev) => {
          const params = new URLSearchParams(prev);
          if (next === fallback) params.delete(name);
          else params.set(name, next);
          return params;
        },
        { replace: true },
      ),
    [fallback, name, setSearchParams],
  );
  return [value, setValue] as const;
}
