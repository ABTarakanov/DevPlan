// @vitest-environment jsdom
import { MantineProvider } from "@mantine/core";
import { fireEvent, render, screen } from "@testing-library/react";
import { createRoutesStub } from "react-router";
import { describe, expect, it } from "vitest";

import Login from "./login";

function renderLogin(action: () => unknown) {
  const Stub = createRoutesStub([{ path: "/login", Component: Login, action }]);
  render(
    <MantineProvider>
      <Stub initialEntries={["/login"]} />
    </MantineProvider>,
  );
}

describe("экран входа", () => {
  it("спрашивает логин и пароль", async () => {
    renderLogin(() => null);

    expect(
      await screen.findByRole("heading", { name: "Вход" }),
    ).toBeInTheDocument();
    expect(screen.getByLabelText(/Логин/)).toHaveAttribute(
      "autocomplete",
      "username",
    );
    expect(screen.getByLabelText(/Пароль/)).toHaveAttribute("type", "password");
  });

  it("показывает отказ API", async () => {
    renderLogin(() => ({ error: "Неверный логин или пароль." }));
    fireEvent.change(await screen.findByLabelText(/Логин/), {
      target: { value: "admin" },
    });
    fireEvent.change(screen.getByLabelText(/Пароль/), {
      target: { value: "wrong-password" },
    });

    fireEvent.click(screen.getByRole("button", { name: "Войти" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Неверный логин или пароль.",
    );
  });
});
