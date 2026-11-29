type ContractDates = { startDate?: string | null; endDate?: string | null };
type DossierDates = { startDate?: string | null; deadline?: string | null };

/** A contract date (`YYYY-MM-DD…`, no zone) as the UTC midnight the dossier form stores. */
const fromContract = (date?: string | null): string | null =>
  date ? `${date.slice(0, 10)}T00:00:00.000Z` : null;

/**
 * The design dossier's start and deadline after choosing a contract (NICON feedback row 33).
 * A date still empty, or still the one taken from the previously chosen contract, follows the
 * new contract; a date the user typed stays. A contract without a date leaves that date alone.
 */
export function datesFromContract(
  current: DossierDates,
  previous: ContractDates | undefined,
  next: ContractDates | undefined,
): { startDate: string | null; deadline: string | null } {
  const follow = (
    value: string | null | undefined,
    before?: string | null,
    after?: string | null,
  ) => {
    const taken = fromContract(after);
    if (!taken) return value ?? null;
    // Compare the day only: a saved dossier holds the API form (no zone or milliseconds).
    return !value || value.slice(0, 10) === before?.slice(0, 10) ? taken : value;
  };
  return {
    startDate: follow(current.startDate, previous?.startDate, next?.startDate),
    deadline: follow(current.deadline, previous?.endDate, next?.endDate),
  };
}
