const CONVERT_NOTE = /^\[Convert\] customerId=\d*, opportunityId=(\d*)(?: — ([\s\S]*))?$/;
const UNCONVERT_NOTE = /^\[Unconvert\] outcome=(\w+)$/;

/**
 * The server stores the lead's convert and undo-convert history lines as a tagged string. Staff read
 * a sentence instead; any other note stays as typed. The match is by shape so old rows read well too.
 */
export function leadActivityText(content: string, t: (key: string) => string): string {
  const converted = CONVERT_NOTE.exec(content);
  if (converted) {
    const [, opportunityId, note] = converted;
    const text = t(
      opportunityId ? "leads.activity.convertedWithOpportunity" : "leads.activity.converted",
    );
    return note ? `${text} ${note}` : text;
  }
  const outcome = UNCONVERT_NOTE.exec(content)?.[1];
  if (outcome) {
    const key = `leads.unconvert.done.${outcome}`;
    const text = t(key);
    if (text !== key) return text;
  }
  return content;
}
