/** Sends the browser to another page, outside the SPA (the provider's sign-out). */
export function leaveTo(url: string): void {
  window.location.assign(url);
}
