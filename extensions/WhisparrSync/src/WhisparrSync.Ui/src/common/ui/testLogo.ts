/** Which logo a button draws. */
export function drawnLogo(button: HTMLElement): "waiting" | "colour" | "outline" {
  if (button.querySelector(".animate-spin") !== null) return "waiting";
  return button.querySelector('circle[fill="#7137c8"]') === null ? "outline" : "colour";
}
