// Browser smoke tests for the real React components with isolated API doubles.
const { build } = require('esbuild');
const fs = require('node:fs');
const { execFileSync } = require('node:child_process');
const dir = fs.mkdtempSync('/tmp/landzo-membership-');
const providers = `
import React from 'react';
export { View as SafeAreaView } from 'react-native';
export default () => <span/>;
export const BrokerCardEditor=()=>null;
export const authService={getAccessToken:()=>'fixture'};
const free={dailyLimit:2,brokerCard:false,extraSearches:false};
const premium={dailyLimit:6,brokerCard:true,extraSearches:true};
const active=location.hash==='#premium';
const member={userId:'fixture',fullName:'Test member',tier:active?'Premium':'Free',premium:active,source:'Registration',
  status:'Active',searches:0,activatedAt:new Date().toISOString()};
export const mobileApi={membership:async()=>({member,features:active?premium:free,plans:{free,premium},history:[]})};
export const api={memberships:async path=>{
  if(path==='summary')return {total:1,free:1,premium:0,expired:0,conversion:0,simulation:false};
  if(path.startsWith('users?'))return {total:1,page:1,size:20,items:[member]};
  if(path==='users/fixture')return {member};
  if(path==='plans')return {freeAllowance:2,premiumAdditionalAllowance:4,extraSearchesEnabled:true,brokerCardsEnabled:true,model:'Undecided',revision:1};
  return [];
}};
`;
async function run() {
  await build({
    stdin: { resolveDir: process.cwd(), loader: 'tsx', contents: `
      import React from 'react';
      import {createRoot} from 'react-dom/client';
      import {MembershipProvider,MembershipStatusCard} from './apps/mobile/src/components/MembershipAccess';
      import {MembershipManagement} from './apps/admin-web/src/components/MembershipManagement';
      const mode=location.hash.slice(1);
      const root=createRoot(document.getElementById('root'));
      root.render(mode==='admin'?<MembershipManagement/>:<MembershipProvider user="fixture">
        <MembershipStatusCard/><MembershipStatusCard profile/></MembershipProvider>);
      const wait=()=>new Promise(r=>setTimeout(r,500));
      function check(label) { if(!document.body.innerText.includes(label))throw Error(label); }
      function click(label) { Array.from(document.querySelectorAll('button,[role=button]'))
        .find(node=>node.getAttribute('aria-label')===label||node.innerText===label).click(); }
      (async()=>{
        await wait();
        if(mode==='admin'){
          check('Test member');click('View details');await wait();check('Audit history');
          if(document.body.innerText.includes('Development only'))throw Error('unexpected simulation');
          click('Close');click('Plans & permissions');await wait();check('Save configuration');
        }else{
          if(mode==='premium'){check('Manage Membership');check('Open card');click('View details');}
          else {check('View access');click('Explore Premium');}
          await wait();check('Compare benefits');check('Google Play Billing');
          if(!document.querySelector('[aria-disabled=true][aria-label*="Coming Soon"]'))throw Error('upgrade enabled');
        }
        document.body.dataset.result='pass';
      })();` },
    outfile: dir+'/test.js', bundle:true, jsx:'automatic', loader:{'.ttf':'file'},
    alias:{'react-native':'react-native-web'}, define:{'process.env.NODE_ENV':'"production"',__DEV__:'false'},
    plugins:[{name:'fixtures',setup(b){
      b.onResolve({filter:/^(\.\.\/services\/(api|auth)|\.\/BrokerCardView|react-native-safe-area-context|@expo\/vector-icons\/MaterialCommunityIcons)$/},
        ()=>({path:'fixture',namespace:'test'}));
      b.onLoad({filter:/.*/,namespace:'test'},()=>({contents:providers,loader:'jsx',resolveDir:process.cwd()}));
    }}],
  });
  fs.writeFileSync(dir+'/index.html','<!doctype html><meta charset="utf-8"><link rel="stylesheet" href="test.css"><div id="root"></div><script src="test.js"></script>');
  for (const mode of ['free','premium','admin']) {
    const html=execFileSync('google-chrome',['--headless','--disable-gpu','--disable-background-networking',
      '--user-data-dir='+dir+'/browser','--virtual-time-budget=5000','--dump-dom','file://'+dir+'/index.html#'+mode],
      {encoding:'utf8',timeout:25000});
    if(!html.includes('data-result="pass"'))throw Error(mode+' failed '+html.replace(/<[^>]*>/g,'').slice(-500));
    console.log(mode+' passed');
  }
}
run().catch(e=>{console.error(e.message);process.exitCode=1;});
