import { useEffect, useRef, useState } from 'react';
import { api } from '../services/api';
import './operationalForms.css';
import './membership.css';

type Summary = { total:number; free:number; premium:number; expired:number; conversion:number; simulation:boolean };
type Member = { userId:string; fullName:string; phone?:string; email?:string; tier:string; status:string; activatedAt:string; expiresAt?:string; source:string; searches:number };
type List = { items:Member[]; total:number; page:number; size:number };
type Settings = { freeAllowance:number; premiumAdditionalAllowance:number; extraSearchesEnabled:boolean; brokerCardsEnabled:boolean; model:string; revision:number };
type Audit = { id:string; actorId?:string; action:string; source:string; detail:string; recordedAt:string };
const date = (value?:string) => value ? new Date(value).toLocaleString('en-IN',{timeZone:'Asia/Kolkata'}) : '—';
const button='btn btn-sm btn-secondary';
const failure=(e:unknown)=>e instanceof Error ? e.message : 'Could not load memberships. Please retry.';

function History({events}:{events:Audit[]}) {
  return <section className="review-section"><h4>Audit history</h4>
    {!events.length && <p>No changes recorded.</p>}
    {events.map(e=><p key={e.id}><strong>{e.action}</strong> · {e.source} · {date(e.recordedAt)}<br/>
      {e.actorId && <>Administrator {e.actorId}<br/></>}{e.detail}</p>)}</section>;
}

function Details({id,simulation,close,changed}:{id:string;simulation:boolean;close:()=>void;changed:()=>void}) {
  const dialog=useRef<HTMLDialogElement>(null);
  const [member,setMember]=useState<Member>();
  const [events,setEvents]=useState<Audit[]>([]);
  const [expiry,setExpiry]=useState('');
  const [busy,setBusy]=useState(false);
  const [error,setError]=useState('');
  const [page,setPage]=useState(1);
  const [revision,refresh]=useState(0);
  useEffect(()=>{dialog.current?.showModal();},[]);
  useEffect(()=>{
    const ctl=new AbortController();
    const options={signal:ctl.signal};
    Promise.all([api.memberships<{member:Member}>('users/'+id,options),api.memberships<Audit[]>('history?userId='+id+'&page='+page,options)])
      .then(([data,history])=>{if (!ctl.signal.aborted){setMember(data.member);setEvents(history);}})
      .catch(e=>{if (!ctl.signal.aborted) setError(failure(e));});
    return ()=>ctl.abort();
  },[id,page,revision]);
  async function simulate(state:string) {
    setBusy(true);
    setError('');
    try {
      await api.memberships('users/'+id+'/simulate',{method:'POST',body:JSON.stringify({state,expiresAt:expiry && state==='Active'?new Date(expiry).toISOString():null})});
      setPage(1);refresh(x=>x+1);changed();
    } catch(e){setError(failure(e));} finally {setBusy(false);}
  }
  return <dialog ref={dialog} className="review-dialog operational-dialog" onCancel={close} aria-label="Membership details">
    <div className="review-dialog-header"><h2>{member?.fullName || 'Membership details'}</h2><button className={button} onClick={close}>Close</button></div>
    {error && <p role="alert">{error}</p>}
    {!member && !error && <div className="membership-loading" aria-label="Loading details"/>}
    {member && <>
      <p>{id}<br/>{member.email} · {member.phone || 'No phone registered'}</p>
      <dl className="review-details">{Object.entries({Membership:member.tier,Status:member.status,Source:member.source,
        'Searches today':member.searches,Activated:date(member.activatedAt),Expires:date(member.expiresAt)})
        .map(([key,value])=><div key={key}><dt>{key}</dt><dd>{value}</dd></div>)}</dl>
      {simulation && <fieldset disabled={busy} className="operational-fields"><legend>Development only · No purchase</legend>
        <label>Optional active expiry (local time)<input className="text-input" type="datetime-local" value={expiry} onChange={e=>setExpiry(e.target.value)}/></label>
        <div className="operation-actions">{['Free','Active','Expired','Revoked'].map(state=>
          <button className={button} key={state} onClick={()=>void simulate(state)}>{state==='Active'?'Active Premium':state}</button>)}</div></fieldset>}
      <History events={events}/>
      <button className={button} disabled={page===1} onClick={()=>setPage(page-1)}>Previous</button>
      <button className={button} disabled={events.length<50} onClick={()=>setPage(page+1)}>Next</button>
    </>}
  </dialog>;
}

function Configuration({changed}:{changed:()=>void}) {
  const [settings,setSettings]=useState<Settings>();
  const [events,setEvents]=useState<Audit[]>([]);
  const [message,setMessage]=useState('');
  const [busy,setBusy]=useState(false);
  const [revision,refresh]=useState(0);
  const [page,setPage]=useState(1);
  useEffect(()=>{
    const ctl=new AbortController();
    api.memberships<Settings>('plans',{signal:ctl.signal}).then(setSettings).catch(e=>{if(!ctl.signal.aborted)setMessage(failure(e));});
    return ()=>ctl.abort();
  },[revision]);
  useEffect(()=>{
    const ctl=new AbortController();
    api.memberships<Audit[]>('history?page='+page,{signal:ctl.signal}).then(setEvents).catch(e=>{if(!ctl.signal.aborted)setMessage(failure(e));});
    return ()=>ctl.abort();
  },[revision,page]);
  async function save() {
    setBusy(true);setMessage('');
    try {
      await api.memberships('plans',{method:'PUT',body:JSON.stringify(settings)});
      setMessage('Plan and permissions saved.');setPage(1);refresh(x=>x+1);changed();
    } catch(e){setMessage(failure(e));} finally {setBusy(false);}
  }
  return <form className="operational-form" onSubmit={e=>{e.preventDefault();void save();}}>
    <h3>Plans and feature permissions</h3>
    <p>Changes affect daily search access immediately. Billing is unavailable.</p>
    {message && <p role="status">{message}</p>}
    {!settings && !message && <div className="membership-loading"/>}
    {settings && <fieldset className="operational-fields" disabled={busy}>
      {(['freeAllowance','premiumAdditionalAllowance'] as const).map(key=><label key={key}>
        {key==='freeAllowance'?'Free daily searches':'Additional Premium searches'}
        <input type="number" required min="0" max="30" className="text-input" value={Number.isFinite(settings[key]) ? settings[key] : ''}
          onChange={e=>setSettings({...settings,[key]:e.target.valueAsNumber})}/></label>)}
      <label>Future Premium model<select className="text-input" value={settings.model} onChange={e=>setSettings({...settings,model:e.target.value})}>
        {['Undecided','Recurring','Lifetime'].map(v=><option key={v}>{v}</option>)}</select></label>
      <div>{(['extraSearchesEnabled','brokerCardsEnabled'] as const).map(key=><label key={key} className="operational-checkbox">
        <input type="checkbox" checked={settings[key]} onChange={e=>setSettings({...settings,[key]:e.target.checked})}/>
        {key==='extraSearchesEnabled'?'Additional Premium searches':'Premium Digital Broker Card'}</label>)}</div>
      <button className="btn btn-primary">Save configuration</button>
    </fieldset>}
    <button className={button} type="button" onClick={()=>{setMessage('');refresh(x=>x+1);}}>Reload</button>
    <History events={events}/>
    <div className="operation-actions"><button type="button" className={button} disabled={page===1} onClick={()=>setPage(page-1)}>Previous</button>
      <button type="button" className={button} disabled={events.length<50} onClick={()=>setPage(page+1)}>Next</button></div>
  </form>;
}

export function MembershipManagement() {
  const [summary,setSummary]=useState<Summary>();
  const [rows,setRows]=useState<List>();
  const [q,search]=useState('');
  const [filter,select]=useState('');
  const [sort,order]=useState('name');
  const [page,setPage]=useState(1);
  const [desc,reverse]=useState(false);
  const [config,edit]=useState(false);
  const [revision,refresh]=useState(0);
  const [id,view]=useState('');
  const [error,setError]=useState('');
  const changed=()=>refresh(x=>x+1);
  useEffect(()=>{
    const ctl=new AbortController();
    setError('');setRows(undefined);
    const params=new URLSearchParams({q,sort,page:String(page),descending:String(desc)});
    if(filter==='Free')params.set('tier','Free');
    else if(filter){params.set('tier','Premium');params.set('status',filter);}
    const timer=setTimeout(()=>{
      Promise.all([api.memberships<Summary>('summary',{signal:ctl.signal}),api.memberships<List>('users?'+params,{signal:ctl.signal})])
        .then(([s,r])=>{if(!ctl.signal.aborted){setSummary(s);setRows(r);}})
        .catch(e=>{if(!ctl.signal.aborted)setError(failure(e));});
    },250);
    return ()=>{clearTimeout(timer);ctl.abort();};
  },[q,sort,page,desc,filter,revision]);
  return <section className="operations-view membership-view">
    <div className="operational-tabs"><button className={button} aria-pressed={!config} onClick={()=>edit(false)}>Members</button>
      <button className={button} aria-pressed={config} onClick={()=>edit(true)}>Plans &amp; permissions</button></div>
    {config?<Configuration changed={changed}/>:<>
      {summary && <div className="membership-stats">{Object.entries({'Registered customers':summary.total,'Free access':summary.free,
        'Active Premium':summary.premium,'Expired Premium':summary.expired,'Premium conversion':summary.conversion+'%'}).map(([k,v])=>
        <div key={k}>{k}<strong>{v}</strong></div>)}</div>}
      <p>Expired and revoked memberships have Free access. Search counts reset at midnight IST.</p>
      <div className="review-filters">
        <label>Search<input type="search" className="text-input" value={q} placeholder="Name, ID, email or phone" onChange={e=>{search(e.target.value);setPage(1);}}/></label>
        <label>Membership<select className="text-input" value={filter} onChange={e=>{select(e.target.value);setPage(1);}}>
          <option value="">All users</option><option>Free</option><option value="Active">Active Premium</option>
          <option value="Expired">Expired Premium</option><option value="Revoked">Revoked Premium</option></select></label>
        <label>Sort by<select className="text-input" value={sort} onChange={e=>{order(e.target.value);setPage(1);}}>
          <option value="name">Name</option><option value="activation">Activation</option><option value="expiry">Expiry</option><option value="usage">Searches</option></select></label>
      </div>
      <div className="operation-actions"><button className={button} onClick={()=>{reverse(!desc);setPage(1);}}>{desc?'Descending ↓':'Ascending ↑'}</button>
        <button className={button} onClick={changed}>Refresh</button></div>
      {error?<p role="alert">{error}</p>:!rows?<div aria-label="Loading members" className="membership-loading"/>:!rows.items.length?<p>No matching users.</p>:<>
        <div className="review-table"><table><thead><tr>{['User','Phone','Email','Tier','Status','Activated','Expires','Source','Searches','Actions'].map(k=><th key={k}>{k}</th>)}</tr></thead>
          <tbody>{rows.items.map(m=><tr key={m.userId}><td>{m.fullName}<br/><small>{m.userId}</small></td><td>{m.phone||'—'}</td><td>{m.email||'—'}</td>
            <td>{m.tier}</td><td>{m.status}</td><td>{date(m.activatedAt)}</td><td>{date(m.expiresAt)}</td><td>{m.source}</td><td>{m.searches}</td>
            <td><button className={button} onClick={()=>view(m.userId)}>View details</button></td></tr>)}</tbody></table></div>
        <div className="operation-actions"><button className={button} disabled={page<=1} onClick={()=>setPage(page-1)}>Previous</button>
          Page {page} of {Math.ceil(rows.total/rows.size)} · {rows.total} users
          <button className={button} disabled={page*rows.size>=rows.total} onClick={()=>setPage(page+1)}>Next</button></div>
      </>}
      {id && <Details id={id} close={()=>view('')} changed={changed} simulation={!!summary?.simulation}/>}
    </>}
  </section>;
}
