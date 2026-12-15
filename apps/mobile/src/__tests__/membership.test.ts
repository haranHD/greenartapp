import assert from 'node:assert/strict';
import test from 'node:test';
import { activePremium, allowed, type AccountMembership } from '../services/membership';
import { mobileApi } from '../services/api';

const features = { dailyLimit: 8, brokerCard: true, extraSearches: true };
const data: AccountMembership = {
  member: { userId:'a', status:'Active', premium:true, tier:'Premium', activatedAt:'2026-01-01', source:'Development', searches:0 },
  features, plans:{free:{...features,brokerCard:false},premium:features}, history:[],
};
test('Free, missing and revoked memberships cannot unlock a Premium action',()=>{
  assert.equal(activePremium(undefined),false);
  assert.equal(allowed({...data,member:{...data.member,tier:'Free',premium:false}},'brokerCard'),false);
  assert.equal(allowed({...data,member:{...data.member,status:'Revoked'}},'extraSearches'),false);
});
test('active access requires server feature permission and respects nullable or exact expiry',()=>{
  assert.ok(allowed(data,'brokerCard'));
  assert.equal(allowed({...data,features:{...features,brokerCard:false}},'brokerCard'),false);
  const timed={...data,member:{...data.member,expiresAt:new Date(5000).toISOString()}};
  assert.ok(activePremium(timed,4999));
  assert.equal(activePremium(timed,5000),false);
});
test('membership requests use the current login token on every read',async()=>{
  const old=globalThis.fetch;
  const tokens:string[]=[];
  mobileApi.setBaseUrl('https://api.greenart.mock/api/v1');
  globalThis.fetch=async(url,init)=>{
    assert.match(String(url),/\/memberships\/me$/);
    tokens.push(new Headers(init?.headers).get('Authorization')!);
    return Response.json(data);
  };
  try {
    await mobileApi.membership('first');
    await mobileApi.membership('second');
    assert.deepEqual(tokens,['Bearer first','Bearer second']);
  } finally {globalThis.fetch=old;}
});
