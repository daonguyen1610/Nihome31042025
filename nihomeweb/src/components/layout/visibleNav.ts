import { createContext, useContext } from "react";

/** The menu paths the current person can see, so a page follows the menu's own rules. */
export const VisibleNavContext = createContext<ReadonlySet<string>>(new Set());

export const useVisibleNav = () => useContext(VisibleNavContext);
