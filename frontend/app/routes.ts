import {
  index,
  layout,
  route,
  type RouteConfig,
} from "@react-router/dev/routes";

export default [
  route("login", "routes/login.tsx"),
  route("login/code", "routes/login-code.tsx"),
  route("setup-2fa", "routes/setup-2fa.tsx"),
  route("logout", "routes/logout.tsx"),
  layout("routes/app-layout.tsx", [
    index("routes/home.tsx"),
    route("projects", "routes/projects.tsx"),
    route("projects/:id", "routes/project.tsx"),
    route("stages/:id", "routes/stage.tsx"),
    route("unmapped", "routes/unmapped.tsx"),
    route("plans", "routes/plans.tsx"),
    route("plans/:stageId", "routes/plan.tsx"),
    route("workload", "routes/workload.tsx"),
    route("workload/:userId", "routes/workload-user.tsx"),
    route("plan-fact", "routes/plan-fact.tsx"),
    route("alerts", "routes/alerts.tsx"),
    route("agents", "routes/agents.tsx"),
    route("settings/security", "routes/settings-security.tsx"),
    route("settings/forecast", "routes/settings-forecast.tsx"),
    route("users", "routes/users.tsx"),
    route("profile", "routes/profile.tsx"),
  ]),
] satisfies RouteConfig;
