import { Code, Table, Text } from "@mantine/core";
import { Link } from "react-router";

import type { CommitListItem } from "~/api/generated";
import { formatDateTime } from "~/lib/dates";

/** Последние коммиты проекта или стадии: только метаданные, без diff. */
export function CommitTable({
  commits,
  showStage,
}: {
  commits: CommitListItem[];
  showStage?: boolean;
}) {
  if (commits.length === 0)
    return (
      <Text c="dimmed" size="sm">
        Коммитов пока нет.
      </Text>
    );

  return (
    <Table.ScrollContainer minWidth={640}>
      <Table striped verticalSpacing="xs">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Коммит</Table.Th>
            <Table.Th>Когда</Table.Th>
            <Table.Th>Ветка</Table.Th>
            {showStage ? <Table.Th>Стадия</Table.Th> : null}
            <Table.Th>Автор</Table.Th>
            <Table.Th>Изменения</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {commits.map((commit) => (
            <Table.Tr key={commit.Id}>
              <Table.Td>
                <Code>{commit.ShortSha}</Code>
                {commit.Subject ? (
                  <Text size="sm" mt={2}>
                    {commit.Subject}
                  </Text>
                ) : null}
              </Table.Td>
              <Table.Td>{formatDateTime(commit.CommittedAt)}</Table.Td>
              <Table.Td>
                <Code>{commit.Branch ?? "—"}</Code>
              </Table.Td>
              {showStage ? (
                <Table.Td>
                  {commit.StageId ? (
                    <Link to={`/stages/${commit.StageId}`}>
                      {commit.StageKey ?? "стадия"}
                    </Link>
                  ) : (
                    "—"
                  )}
                </Table.Td>
              ) : null}
              <Table.Td>{commit.DisplayName || commit.UserName}</Table.Td>
              <Table.Td>
                {commit.FilesChanged} файл(ов), +{commit.Insertions} / −
                {commit.Deletions}
              </Table.Td>
            </Table.Tr>
          ))}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}
