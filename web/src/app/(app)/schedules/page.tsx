"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { Button, ErrorText, PageHeader, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useCan } from "@/lib/auth";
import { fmtDate } from "@/lib/format";
import type { Schedule } from "@/lib/types";

export default function SchedulesPage() {
  const canEdit = useCan("Editor");
  const queryClient = useQueryClient();
  const schedules = useQuery({ queryKey: ["schedules"], queryFn: () => api.get<Schedule[]>("/schedules") });

  const toggle = useMutation({
    mutationFn: (s: Schedule) => api.post(`/schedules/${s.flowId}/${s.isActive ? "pause" : "resume"}`),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["schedules"] }),
  });

  return (
    <>
      <PageHeader title="Schedules" />
      <p className="mb-4 text-sm text-zinc-500">Cron triggers of published flows. Pausing a schedule deactivates its flow.</p>
      <ErrorText>{[schedules.error, toggle.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
      <Table head={["Flow", "Cron", "Time zone", "Overlap", "Next runs", ""]}>
        {schedules.data?.map((s) => (
          <tr key={s.flowId} data-testid="schedule-row">
            <Td><Link href={`/flows/${s.flowId}`} className="text-zinc-100 hover:text-violet-300">{s.flowName}</Link></Td>
            <Td className="font-mono">{s.cron}</Td>
            <Td>{s.timeZone}</Td>
            <Td>{s.overlap}</Td>
            <Td>
              {s.error ? (
                <span className="text-rose-300">{s.error}</span>
              ) : s.isActive ? (
                <ul className="text-xs">{s.nextRuns.slice(0, 3).map((r) => <li key={r}>{fmtDate(r)}</li>)}</ul>
              ) : (
                <span className="text-zinc-500">Paused</span>
              )}
            </Td>
            <Td className="text-right">
              {canEdit && <Button onClick={() => toggle.mutate(s)}>{s.isActive ? "Pause" : "Resume"}</Button>}
            </Td>
          </tr>
        ))}
      </Table>
      {schedules.isSuccess && schedules.data.length === 0 && <p className="mt-6 text-center text-sm text-zinc-500">No cron triggers yet.</p>}
    </>
  );
}
