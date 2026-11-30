import { describe, expect, it, vi } from "vitest";

import {
  createApiClient,
  forwardedCookieHeader,
  isCrossSiteRequest,
  problemMessage,
  withSetCookies,
} from "./api.server";
import { getAuthMe } from "./generated";

const URL_WEB = "http://localhost:8091/login";

function post(headers: Record<string, string>) {
  return new Request(URL_WEB, { method: "POST", headers });
}

describe("cookie для API", () => {
  it("передаёт в API только cookie сессии", () => {
    expect(
      forwardedCookieHeader(
        "theme=dark; __Host-devplan_session=abc; other=1; __Host-devplan_2fa=xyz",
      ),
    ).toBe("__Host-devplan_session=abc; __Host-devplan_2fa=xyz");
  });

  it("без cookie API заголовка нет", () => {
    expect(forwardedCookieHeader("theme=dark")).toBeUndefined();
    expect(forwardedCookieHeader(null)).toBeUndefined();
  });

  it("клиент отправляет cookie сессии и собирает Set-Cookie ответа", async () => {
    const fetchMock = vi.fn((request: Request) => {
      expect(request.headers.get("cookie")).toBe("__Host-devplan_session=abc");
      expect(request.url).toBe("http://api.test/api/v1/auth/me");
      const headers = new Headers({ "Content-Type": "application/json" });
      headers.append(
        "Set-Cookie",
        "__Host-devplan_session=new; path=/; secure; httponly",
      );
      return Promise.resolve(new Response("{}", { status: 200, headers }));
    });
    vi.stubGlobal("fetch", fetchMock);
    vi.stubEnv("API_BASE_URL", "http://api.test");
    const setCookies: string[] = [];
    const client = createApiClient(
      new Request(URL_WEB, {
        headers: { Cookie: "a=1; __Host-devplan_session=abc" },
      }),
      setCookies,
    );

    await getAuthMe({ client });

    expect(fetchMock).toHaveBeenCalledOnce();
    expect(setCookies).toEqual([
      "__Host-devplan_session=new; path=/; secure; httponly",
    ]);
  });

  it("Set-Cookie API уходят браузеру", () => {
    const response = withSetCookies(new Response(null, { status: 302 }), [
      "a=1",
      "b=2",
    ]);
    expect(response.headers.getSetCookie()).toEqual(["a=1", "b=2"]);
  });
});

describe("защита от запросов с чужого сайта", () => {
  it("пропускает запросы со своей страницы", () => {
    expect(isCrossSiteRequest(post({ "Sec-Fetch-Site": "same-origin" }))).toBe(
      false,
    );
    expect(isCrossSiteRequest(post({ Origin: "http://localhost:8091" }))).toBe(
      false,
    );
  });

  it("отклоняет POST с другого сайта", () => {
    expect(isCrossSiteRequest(post({ "Sec-Fetch-Site": "cross-site" }))).toBe(
      true,
    );
    expect(isCrossSiteRequest(post({ "Sec-Fetch-Site": "same-site" }))).toBe(
      true,
    );
    expect(isCrossSiteRequest(post({ Origin: "http://evil.test" }))).toBe(true);
    expect(isCrossSiteRequest(post({ Origin: "null" }))).toBe(true);
  });

  it("не трогает чтение", () => {
    expect(
      isCrossSiteRequest(
        new Request(URL_WEB, { headers: { "Sec-Fetch-Site": "cross-site" } }),
      ),
    ).toBe(false);
  });
});

describe("текст ошибки API", () => {
  it("берёт title или detail ProblemDetails", () => {
    expect(problemMessage({ title: "Неверный логин или пароль." }, "x")).toBe(
      "Неверный логин или пароль.",
    );
    expect(problemMessage({ title: "t", detail: "Подробно" }, "x")).toBe(
      "Подробно",
    );
  });

  it("ошибки проверки полей и неизвестное — запасной текст", () => {
    expect(
      problemMessage(
        { title: "One or more validation errors occurred.", errors: {} },
        "Проверьте поля.",
      ),
    ).toBe("Проверьте поля.");
    expect(problemMessage(undefined, "Повторите позже.")).toBe(
      "Повторите позже.",
    );
  });
});
