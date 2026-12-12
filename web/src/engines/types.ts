export type Out = { name: string; blob: Blob };
export type Progress = (fraction: number, note?: string) => void;

/** Thrown for problems the user can act on; the message is shown as is. */
export class UserError extends Error {}

export const vendor = (path: string) => `${import.meta.env.BASE_URL}vendor/${path}`;
