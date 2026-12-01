import { Table, Text } from "@mantine/core";

import type { ModelTokenUsage } from "~/api/generated";
import { formatNumber } from "~/lib/dates";

/** Токены по моделям: одна строка — одна модель, итог — сумма по всем. */
export function ModelUsageTable({ models }: { models: ModelTokenUsage[] }) {
  if (models.length === 0) {
    return (
      <Text c="dimmed">
        Данных по моделям пока нет: они появятся вместе с сессиями.
      </Text>
    );
  }

  const totals = models.reduce(
    (sum, model) => ({
      Turns: sum.Turns + model.Turns,
      Input: sum.Input + model.TokensInput,
      Output: sum.Output + model.TokensOutput,
      Cache: sum.Cache + model.TokensCacheCreation + model.TokensCacheRead,
      Total: sum.Total + model.TokensTotal,
    }),
    { Turns: 0, Input: 0, Output: 0, Cache: 0, Total: 0 },
  );

  return (
    <Table.ScrollContainer minWidth={720}>
      <Table verticalSpacing="xs">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Модель</Table.Th>
            <Table.Th ta="right">Сессии</Table.Th>
            <Table.Th ta="right">Ходы</Table.Th>
            <Table.Th ta="right">Input</Table.Th>
            <Table.Th ta="right">Output</Table.Th>
            <Table.Th ta="right">Cache</Table.Th>
            <Table.Th ta="right">Всего</Table.Th>
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {models.map((model) => (
            <Table.Tr key={model.Model}>
              <Table.Td>
                <Text ff="monospace">{model.Model}</Text>
              </Table.Td>
              <Table.Td ta="right">{model.Sessions}</Table.Td>
              <Table.Td ta="right">{model.Turns}</Table.Td>
              <Table.Td ta="right">{formatNumber(model.TokensInput)}</Table.Td>
              <Table.Td ta="right">{formatNumber(model.TokensOutput)}</Table.Td>
              <Table.Td ta="right">
                {formatNumber(
                  model.TokensCacheCreation + model.TokensCacheRead,
                )}
              </Table.Td>
              <Table.Td ta="right">
                <Text fw={600}>{formatNumber(model.TokensTotal)}</Text>
              </Table.Td>
            </Table.Tr>
          ))}
          {models.length > 1 ? (
            <Table.Tr>
              <Table.Td>
                <Text fw={600}>Итого</Text>
              </Table.Td>
              <Table.Td ta="right">—</Table.Td>
              <Table.Td ta="right">{totals.Turns}</Table.Td>
              <Table.Td ta="right">{formatNumber(totals.Input)}</Table.Td>
              <Table.Td ta="right">{formatNumber(totals.Output)}</Table.Td>
              <Table.Td ta="right">{formatNumber(totals.Cache)}</Table.Td>
              <Table.Td ta="right">
                <Text fw={600}>{formatNumber(totals.Total)}</Text>
              </Table.Td>
            </Table.Tr>
          ) : null}
        </Table.Tbody>
      </Table>
    </Table.ScrollContainer>
  );
}
