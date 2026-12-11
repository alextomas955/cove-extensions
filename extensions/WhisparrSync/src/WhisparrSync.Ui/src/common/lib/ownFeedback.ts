// Mutation meta for a press whose surface states its own failure. Cove's QueryClient reports every
// failed mutation globally unless this key is set, which would put a second message beside it.
export const OWN_FEEDBACK = { suppressGlobalError: true };
