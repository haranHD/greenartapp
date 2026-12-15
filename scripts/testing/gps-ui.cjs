// Run from the repository root after generating the GPS_FIXTURE_DIR=.../docs/gps test images.
const { build } = require('esbuild');
const fs = require('node:fs');
const { execFileSync } = require('node:child_process');
const dir = fs.mkdtempSync('/tmp/landzo-gps-');
const output = process.cwd() + '/docs/gps';
const mock = `
import React from 'react';
const grant=async()=>({granted:true});
export const Camera={requestCameraPermissionsAsync:grant}, requestForegroundPermissionsAsync=grant,
hasServicesEnabledAsync=async()=>true,Accuracy={High:1},randomUUID=()=>'fixture',useSafeAreaInsets=()=>({top:0,bottom:0});
export const watchPositionAsync=async(_,cb)=>{cb({timestamp:Date.now(),coords:{latitude:11.277612,longitude:77.587234,accuracy:9}});return {remove(){}}};
export const CameraView=React.forwardRef((props,ref)=>{
  React.useEffect(()=>{const timer=setTimeout(props.onCameraReady,10);return ()=>clearTimeout(timer)},[]);
  React.useImperativeHandle(ref,()=>({takePictureAsync:async()=>({uri:'original.jpg',width:900,height:1200})}));
  return <img src="original.jpg" style={{width:'100%',height:'100%',objectFit:'cover'}}/>
});
export const mobileApi={getBaseUrl:()=>''};
const now=new Date().toISOString();
export const api={
  gpsEvidence:async()=>[{id:'fixture',latitude:11.277612,longitude:77.587234,selectedLatitude:11.275612,selectedLongitude:77.587234,
    accuracy:9,quality:'Preferred',mismatch:true,distance:222,mocked:true,history:[],readingAt:now,capturedAt:now,receivedAt:now}],
  fetchAuthorizedMediaObjectUrl:async p=>p.split('/').pop()+'.jpg',
  reviewEvidence:async(_,id,status)=>({id:status,status,reviewedAt:now,reviewerId:'Test reviewer'})
};
export const GoogleMapsExplorer=()=>null;
`;
async function run() {
  for(const file of ['original.jpg','watermarked.jpg']) fs.copyFileSync(output+'/'+file,dir+'/'+file);
  await build({stdin:{resolveDir:process.cwd(),loader:'tsx',contents:`
import React from 'react';
import {createRoot} from 'react-dom/client';
import {GpsCamera} from './apps/mobile/src/components/GpsCamera';
import {GpsReview} from './apps/admin-web/src/components/GpsReview';
import './apps/admin-web/src/components/operationalForms.css';
import lines from './docs/gps/lines.json';
window.XMLHttpRequest=class {
  open(){} setRequestHeader(){} send(){this.status=200;this.response={preferred:20,maximum:50,seconds:15,mismatch:true,distance:222,lines};this.onload()}
};
const mode=location.hash.slice(1);
const root=createRoot(document.getElementById('root'));
root.render(mode==='admin'?<GpsReview listing={{id:'test',latitude:11.275612,longitude:77.587234}}/>:<GpsCamera listing="test" token="fixture" close={()=>{}} saved={()=>{}}/>);
const wait=()=>new Promise(r=>setTimeout(r,150));
const has=t=>document.body.innerText.includes(t);
const click=t=>Array.from(document.querySelectorAll('button,[role=button],div')).find(b=>b.innerText===t)?.click();
(async()=>{
 await wait();
 if(mode==='admin'){
   if(!has('Location mismatch'))throw Error('missing mismatch');
   for(const [title,state] of Object.entries({'Accept Evidence':'Accepted','Request Replacement':'Replacement','Reject Evidence':'Rejected','Flag for Review':'Flagged'})){
     click(title);await wait();if(!has(state))throw Error(state);
   }
 }else{
   if(!has('Excellent'))throw Error('missing GPS');
   if(mode==='preview'){
     const snap=()=>document.querySelector('[aria-label="Take GPS photo"]').click();
     snap();await wait();if(!has('Use Photo')||!has('LANDZO'))throw Error('missing preview');
     click('Retake');await wait();if(!has('Excellent'))throw Error('retake');
     snap();await wait();if(!has('Use Photo')||!has('Location mismatch'))throw Error('second preview');
   }
 }
 document.body.setAttribute('data-result','pass');
})();
`},loader:{'.ttf':'file'},bundle:true,outfile:dir+'/ui.js',jsx:'automatic',define:{'process.env.NODE_ENV':'"production"',__DEV__:'false'},
alias:{'react-native':'react-native-web'},plugins:[{name:'providers',setup(b){
  b.onResolve({filter:/^(expo-camera|expo-location|expo-crypto|react-native-safe-area-context|\.\.\/services\/api|\.\/GoogleMapsExplorer)$/},()=>({path:'mock',namespace:'mock'}));
  b.onLoad({filter:/.*/,namespace:'mock'},()=>({contents:mock,loader:'jsx',resolveDir:process.cwd()}));
}}]});
  fs.writeFileSync(dir+'/index.html','<!doctype html><meta charset="UTF-8"><link rel="stylesheet" href="ui.css"><style>body{margin:0;font:15px system-ui;color:#240046}section{padding:18px}button{padding:8px;color:#240046;background:white;border:1px solid #ddd;border-radius:6px}</style><div id="root"></div><script src="ui.js"></script>');
  for(const mode of process.argv.length > 2 ? process.argv.slice(2) : ['camera','preview','admin']){
    const html=execFileSync('google-chrome',['--headless','--disable-gpu','--disable-background-networking','--user-data-dir='+dir+'/profile','--window-size='+(mode==='admin'?'890,1150':'400,850'),'--virtual-time-budget=3500','--dump-dom','--screenshot='+output+'/'+mode+'.png','file://'+dir+'/index.html#'+mode],{encoding:'utf8',timeout:20000});
    if(!html.includes('data-result="pass"'))throw Error(mode+' failed '+html.slice(-400));
    console.log(mode+' passed');
  }
}
run().catch(e=>{console.error(e.message);process.exitCode=1});
