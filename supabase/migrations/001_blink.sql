-- Apply once to a new Supabase project. The UI never hard-deletes records.
begin;
create sequence public.blink_revision;
create table public.items (
  "ownerId" uuid not null references auth.users(id) on delete cascade,
  id uuid not null,
  content text not null check (length(btrim(content)) > 0),
  "isTodo" boolean not null default false,
  done boolean not null default false,
  pinned boolean not null default false,
  "createdAt" bigint not null,
  "updatedAt" bigint not null,
  "doneAt" bigint,
  "deletedAt" bigint,
  revision bigint not null,
  primary key ("ownerId", id),
  check (done = ("doneAt" is not null) and (not done or "isTodo"))
);
create index items_changes on public.items ("ownerId", revision);

-- Serialize revision allocation per account until commit. A delta read must
-- never advance past a lower revision still held by an uncommitted writer.
create function public.blink_stamp() returns trigger
language plpgsql set search_path = '' as $$
begin
  perform pg_advisory_xact_lock(hashtextextended(new."ownerId"::text, 0));
  new.revision := nextval('public.blink_revision');
  return new;
end;
$$;
create trigger stamp before insert or update on public.items
  for each row execute function public.blink_stamp();

-- Receipts survive a lost HTTP response. A late replay must not undo a newer edit.
create table public.blink_receipts (
  owner_id uuid not null references auth.users(id) on delete cascade,
  request_id uuid not null,
  primary key (owner_id, request_id)
);
alter table public.items enable row level security;
alter table public.blink_receipts enable row level security;
revoke all on public.items, public.blink_receipts from public, anon, authenticated;
grant select, insert, update on public.items to authenticated;
grant select, insert on public.blink_receipts to authenticated;
grant usage on sequence public.blink_revision to authenticated;
create policy own_items on public.items for all to authenticated
  using ("ownerId" = (select auth.uid()))
  with check ("ownerId" = (select auth.uid()));
create policy own_receipts on public.blink_receipts for all to authenticated
  using (owner_id = (select auth.uid()))
  with check (owner_id = (select auth.uid()));

-- Each request is a create, a field patch, or a batch soft-delete/undo.
-- Only explicit undo clears a tombstone. Concurrent edits of distinct fields compose.
create function public.blink_apply(p_owner uuid, p_request uuid, p_ids uuid[], p_patch jsonb)
returns void language plpgsql security invoker set search_path = '' as $$
begin
  if auth.uid() is null or auth.uid() is distinct from p_owner then
    raise insufficient_privilege;
  end if;
  insert into public.blink_receipts values (p_owner, p_request) on conflict do nothing;
  if not found then return; end if;

  if p_patch ? 'createdAt' then
    insert into public.items ("ownerId", id, content, "isTodo", "createdAt", "updatedAt")
    values (p_owner, p_ids[1], p_patch->>'content', (p_patch->>'isTodo')::boolean,
            (p_patch->>'createdAt')::bigint, (p_patch->>'updatedAt')::bigint);
  else
    update public.items set
      content = coalesce(p_patch->>'content', content),
      "isTodo" = coalesce((p_patch->>'isTodo')::boolean, "isTodo"),
      pinned = coalesce((p_patch->>'pinned')::boolean, pinned),
      done = coalesce((p_patch->>'done')::boolean, done),
      "doneAt" = case when p_patch ? 'doneAt' then (p_patch->>'doneAt')::bigint else "doneAt" end,
      "deletedAt" = case when p_patch ? 'deletedAt' then (p_patch->>'deletedAt')::bigint else "deletedAt" end,
      "updatedAt" = (p_patch->>'updatedAt')::bigint
    where "ownerId" = p_owner and id = any(p_ids)
      and ("deletedAt" is null or p_patch->'deletedAt' = 'null'::jsonb)
      and ("isTodo" or not (p_patch ? 'done') or p_patch ? 'isTodo');
  end if;
end;
$$;
revoke all on function public.blink_apply(uuid, uuid, uuid[], jsonb) from public, anon;
grant execute on function public.blink_apply(uuid, uuid, uuid[], jsonb) to authenticated;
alter publication supabase_realtime add table public.items;
commit;
