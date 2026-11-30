import { SectionPlaceholder } from "~/components/SectionPlaceholder";

export function meta() {
  return [{ title: "Проекты — DevPlan" }];
}

export default function Projects() {
  return (
    <SectionPlaceholder
      title="Проекты"
      stage="02"
      text="Список проектов, стадии, ветки, коммиты и очередь unmapped-активности."
    />
  );
}
