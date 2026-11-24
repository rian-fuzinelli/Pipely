/** Playground examples. Each one shows a different engine behavior; every expression runs as it would in the Worker. */
export interface Example {
  id: string;
  tab: string;
  summary: string;
  items: string;
  set: string;
  when: string;
  trueLabel: string;
  falseLabel: string;
}

const pretty = (value: unknown) => JSON.stringify(value, null, 2);

export const examples: Example[] = [
  {
    id: "route",
    tab: "Sort incoming files",
    summary: "A folder trigger hands over one item per file. Set adds a size in kB; If sends big files one way and the rest another.",
    items: pretty([
      { name: "invoice-0412.pdf", size: 182_400 },
      { name: "notes.txt", size: 912 },
      { name: "scan-0007.png", size: 2_840_000 },
    ]),
    set: pretty({ fields: [{ name: "kb", value: "{{ Math.round($json.size / 1000) }}" }] }),
    when: pretty({ condition: "{{ $json.kb > 100 }}" }),
    trueLabel: "Archive",
    falseLabel: "Keep",
  },
  {
    id: "message",
    tab: "Write a message",
    summary: "One expression keeps its type (the total is a number); text with expressions becomes a string. keepOnlySet drops the rest.",
    items: pretty([
      { customer: "Ada", sku: "PL-200", qty: 3, price: 49.9 },
      { customer: "Grace", sku: "PL-010", qty: 1, price: 12 },
    ]),
    set: pretty({
      keepOnlySet: true,
      fields: [
        { name: "customer", value: "{{ $json.customer }}" },
        { name: "total", value: "{{ +($json.qty * $json.price).toFixed(2) }}" },
        { name: "message", value: "{{ $json.customer }} ordered {{ $json.qty }} × {{ $json.sku }}" },
      ],
    }),
    when: pretty({ condition: "{{ $json.total >= 100 }}" }),
    trueLabel: "Notify sales",
    falseLabel: "Log only",
  },
  {
    id: "earlier",
    tab: "Read earlier nodes",
    summary: "$node['id'] reads the first item another node produced. A missing field is null, never an error.",
    items: pretty([
      { ticket: 4182, tags: ["billing", "urgent"] },
      { ticket: 4183, tags: ["question"] },
    ]),
    set: pretty({
      fields: [
        { name: "batchStart", value: "{{ $node['items'].json.ticket }}" },
        { name: "assignee", value: "{{ $json.owner }}" },
        { name: "receivedOn", value: "{{ $now.slice(0, 10) }}" },
      ],
    }),
    when: pretty({ condition: "{{ $json.tags.includes('urgent') }}" }),
    trueLabel: "Page on-call",
    falseLabel: "Queue",
  },
];
