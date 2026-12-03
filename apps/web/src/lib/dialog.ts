// Opens the dialog as a modal and focuses its safe action (React's autoFocus runs on mount,
// not when a dialog opens).
export function openDialog(dialog: HTMLDialogElement | null): void {
  if (!dialog) return
  dialog.showModal()
  dialog.querySelector<HTMLElement>('[data-autofocus]')?.focus()
}
