// Full-page navigation (for example to the sign-in page from outside the router); a module object
// so tests can spy on it, since jsdom doesn't navigate.
export const browserLocation = {
  assign(url: string): void {
    window.location.assign(url)
  },
}
