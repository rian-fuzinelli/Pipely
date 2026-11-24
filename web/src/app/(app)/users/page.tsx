"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Button, ErrorText, Input, Label, PageHeader, Select, Table, Td } from "@/components/ui";
import { api, errorText } from "@/lib/api";
import { useMe } from "@/lib/auth";
import { fmtDate } from "@/lib/format";
import type { Role, User } from "@/lib/types";

const roles: Role[] = ["Admin", "Editor", "Viewer"];

export default function UsersPage() {
  const me = useMe().data;
  const queryClient = useQueryClient();
  const users = useQuery({ queryKey: ["users"], queryFn: () => api.get<User[]>("/users") });
  const refresh = () => queryClient.invalidateQueries({ queryKey: ["users"] });
  const [form, setForm] = useState({ email: "", password: "", role: "Editor" as Role });

  const create = useMutation({
    mutationFn: () => api.post("/users", form),
    onSuccess: () => {
      setForm({ email: "", password: "", role: "Editor" });
      void refresh();
    },
  });
  const setRole = useMutation({ mutationFn: (u: { id: string; role: Role }) => api.put(`/users/${u.id}/role`, { role: u.role }), onSettled: refresh });
  const remove = useMutation({ mutationFn: (id: string) => api.del(`/users/${id}`), onSettled: refresh });

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    create.mutate();
  };

  return (
    <>
      <PageHeader title="Users" description="Admins manage everything. Editors build and run flows. Viewers can look but not change anything." />
      <form onSubmit={onSubmit} className="mb-8 flex flex-wrap items-end gap-3 rounded-[var(--radius-fitting)] border border-line bg-paper p-5">
        <label className="block w-64"><Label>Email</Label><Input type="email" required value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></label>
        <label className="block w-48"><Label>Password</Label><Input type="password" required autoComplete="new-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} /></label>
        <label className="block w-36">
          <Label>Role</Label>
          <Select value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value as Role })}>{roles.map((r) => <option key={r}>{r}</option>)}</Select>
        </label>
        <Button variant="primary" type="submit" disabled={create.isPending}>Add user</Button>
      </form>
      <ErrorText>{[users.error, create.error, setRole.error, remove.error].filter(Boolean).map(errorText).join(" ")}</ErrorText>
      <Table head={["Email", "Role", "Created", ""]}>
        {users.data?.map((u) => (
          <tr key={u.id} data-testid="user-row">
            <Td className="font-medium">{u.email}</Td>
            <Td>
              <Select aria-label={`Role of ${u.email}`} value={u.role} disabled={u.id === me?.id} onChange={(e) => setRole.mutate({ id: u.id, role: e.target.value as Role })} className="w-32">
                {roles.map((r) => <option key={r}>{r}</option>)}
              </Select>
            </Td>
            <Td>{fmtDate(u.createdAt)}</Td>
            <Td className="text-right">
              {u.id !== me?.id && <Button variant="danger" onClick={() => confirm(`Remove ${u.email}?`) && remove.mutate(u.id)}>Remove</Button>}
            </Td>
          </tr>
        ))}
      </Table>
    </>
  );
}
