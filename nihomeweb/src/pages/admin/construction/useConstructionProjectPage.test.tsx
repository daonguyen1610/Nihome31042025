import { act, cleanup, renderHook } from "@testing-library/react";
import type { PropsWithChildren } from "react";
import { MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, expect, it } from "vitest";
import { useConstructionProjectPage } from "./useConstructionProjectPage";

afterEach(cleanup);

it.each(["dossierId", "batchId"])("clears the %s pin and preserves register filters", (param) => {
  const { result } = renderHook(
    () => ({ ...useConstructionProjectPage(param), location: useLocation() }),
    {
      wrapper: ({ children }: PropsWithChildren) => (
        <MemoryRouter initialEntries={[`/workspace?projectId=7&tab=register&${param}=42#record`]}>
          {children}
        </MemoryRouter>
      ),
    },
  );

  expect(result.current.recordId).toBe(42);
  act(() => result.current.clearRecordId());

  expect(result.current.recordId).toBeUndefined();
  expect(result.current.location.search).toBe("?projectId=7&tab=register");
  expect(result.current.location.hash).toBe("");
});
