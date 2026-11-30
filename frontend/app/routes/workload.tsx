import { SectionPlaceholder } from "~/components/SectionPlaceholder";

export function meta() {
  return [{ title: "Занятость — DevPlan" }];
}

export default function Workload() {
  return (
    <SectionPlaceholder
      title="Занятость"
      stage="04"
      text="Присутствие, активное время, ручные отметки, отсутствия и загрузка команды."
    />
  );
}
